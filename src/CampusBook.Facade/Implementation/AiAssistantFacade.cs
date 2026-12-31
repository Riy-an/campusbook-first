using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CampusBook.DataAccess.Interface;
using CampusBook.Entities;
using CampusBook.Facade.Interface;
using CampusBook.Facade.Services;
using CampusBook.Facade.ViewModels.Ai;
using CampusBook.Framework;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace CampusBook.Facade.Implementation;

public partial class AiAssistantFacade : IAiAssistantFacade
{
    private const string AdminInsightsCacheKey = "ai:admin-insights";

    private readonly IGeminiClient _geminiClient;
    private readonly IBookRepository _bookRepository;
    private readonly ILookupRepository _lookupRepository;
    private readonly IAdminRepository _adminRepository;
    private readonly IAdminFacade _adminFacade;
    private readonly IMemoryCache _cache;
    private readonly ILogger<AiAssistantFacade> _logger;

    public AiAssistantFacade(
        IGeminiClient geminiClient,
        IBookRepository bookRepository,
        ILookupRepository lookupRepository,
        IAdminRepository adminRepository,
        IAdminFacade adminFacade,
        IMemoryCache cache,
        ILogger<AiAssistantFacade> logger)
    {
        _geminiClient = geminiClient;
        _bookRepository = bookRepository;
        _lookupRepository = lookupRepository;
        _adminRepository = adminRepository;
        _adminFacade = adminFacade;
        _cache = cache;
        _logger = logger;
    }

    // -------------------------------------------------------------------------
    // 1. Student AI Book Finder
    // -------------------------------------------------------------------------
    public async Task<BookAssistantResponse> AskBookAssistantAsync(string message, CancellationToken ct = default)
    {
        var cleanMessage = (message ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cleanMessage))
        {
            return new BookAssistantResponse
            {
                Reply = "Tell me what subject, title, budget (in ৳), or condition you are looking for and I will search CampusBook for you.",
                UsedAi = false,
                BrowseUrl = "/" + UrlRewrite.Books.Catalogue
            };
        }

        var categories = (await _lookupRepository.GetAllCategoriesAsync()).Where(c => c.IsActive).ToList();
        var departments = (await _lookupRepository.GetAllDepartmentsAsync()).Where(d => d.IsActive).ToList();

        ParsedBookIntent? intent = null;
        var usedAi = false;

        if (_geminiClient.IsConfigured)
        {
            var catNames = string.Join(", ", categories.Select(c => c.Name));
            var deptNames = string.Join(", ", departments.Select(d => d.Name));
            var sysPrompt = $$"""
                You extract search filters for CampusBook, a university used-book marketplace in Bangladesh (currency: Bangladeshi Taka ৳/tk/taka).
                Return ONLY a valid JSON object matching this exact schema:
                {"keywords":[string],"category":string|null,"department":string|null,"minPrice":number|null,"maxPrice":number|null,"listingType":"Sale"|"Exchange"|"ExclusiveAuction"|null,"condition":"New"|"Good"|"Fair"|"Poor"|null,"sort":"newest"|"price_asc"|"price_desc"|null}
                Rules:
                - category MUST be null or one of these exact names: [{{catNames}}]
                - department MUST be null or one of these exact names: [{{deptNames}}]
                - Keep keywords concise (topic/title/author terms only, omit prices, words like book/taka/fair/exchange).
                - If the user says "under 250 taka or exchange", set maxPrice: 250 and listingType: null (so both affordable sales and exchanges can be considered) OR set listingType if they exclusively want exchange/sale/auction.
                """;

            var rawIntent = await _geminiClient.GenerateAsync(sysPrompt, cleanMessage, jsonResponse: true, temperature: 0.1f, ct: ct);
            intent = AiJson.TryParseJson<ParsedBookIntent>(rawIntent);
            if (intent != null)
            {
                usedAi = true;
            }
        }

        if (intent == null)
        {
            intent = ParseIntentFallback(cleanMessage, categories, departments);
        }

        // Map category & department names safely to active IDs (discard unknown ones)
        int? categoryId = null;
        string? matchedCategoryName = null;
        if (!string.IsNullOrWhiteSpace(intent.Category))
        {
            var cat = categories.FirstOrDefault(c => string.Equals(c.Name, intent.Category.Trim(), StringComparison.OrdinalIgnoreCase));
            if (cat != null)
            {
                categoryId = cat.CategoryId;
                matchedCategoryName = cat.Name;
            }
        }

        int? departmentId = null;
        string? matchedDeptName = null;
        if (!string.IsNullOrWhiteSpace(intent.Department))
        {
            var dept = departments.FirstOrDefault(d =>
                string.Equals(d.Name, intent.Department.Trim(), StringComparison.OrdinalIgnoreCase) ||
                string.Equals(d.Code, intent.Department.Trim(), StringComparison.OrdinalIgnoreCase));
            if (dept != null)
            {
                departmentId = dept.DepartmentId;
                matchedDeptName = dept.Name;
            }
        }

        ExchangeType? listingType = null;
        if (!string.IsNullOrWhiteSpace(intent.ListingType) &&
            Enum.TryParse<ExchangeType>(intent.ListingType, true, out var parsedType) &&
            parsedType != ExchangeType.Donation)
        {
            listingType = parsedType;
        }

        BookCondition? requestedCondition = null;
        if (!string.IsNullOrWhiteSpace(intent.Condition) &&
            Enum.TryParse<BookCondition>(intent.Condition, true, out var parsedCond))
        {
            requestedCondition = parsedCond;
        }

        var keywords = (intent.Keywords ?? new List<string>())
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Select(k => k.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var searchTerm = keywords.Count > 0 ? string.Join(" ", keywords) : null;
        var sort = !string.IsNullOrWhiteSpace(intent.Sort)
            ? intent.Sort
            : (intent.MaxPrice.HasValue ? "price_asc" : "newest");

        var appliedFilters = new List<string>();
        if (!string.IsNullOrWhiteSpace(searchTerm)) appliedFilters.Add($"Keywords: {searchTerm}");
        if (matchedCategoryName != null) appliedFilters.Add($"Category: {matchedCategoryName}");
        if (matchedDeptName != null) appliedFilters.Add($"Department: {matchedDeptName}");
        if (listingType.HasValue) appliedFilters.Add($"Type: {listingType.Value}");
        if (intent.MinPrice.HasValue) appliedFilters.Add($"Min ৳{intent.MinPrice.Value:N0}");
        if (intent.MaxPrice.HasValue) appliedFilters.Add($"Max ৳{intent.MaxPrice.Value:N0}");
        if (requestedCondition.HasValue) appliedFilters.Add($"Condition: {requestedCondition.Value} or better");

        // Primary query
        var matchedBooks = await QueryFilteredBooksAsync(
            searchTerm, categoryId, departmentId, listingType, intent.MinPrice, intent.MaxPrice, requestedCondition, sort);

        // If user asked for both a budget and exchange ("under 250 taka or exchange"), also include exchanges when type was null
        if (matchedBooks.Count == 0 && intent.MaxPrice.HasValue && listingType == null &&
            Regex.IsMatch(cleanMessage, @"\b(exchange|swap|trade)\b", RegexOptions.IgnoreCase))
        {
            matchedBooks = await QueryFilteredBooksAsync(
                searchTerm, categoryId, departmentId, ExchangeType.Exchange, null, null, requestedCondition, sort);
            if (matchedBooks.Count > 0)
            {
                appliedFilters.Add("Included Exchange listings");
            }
        }

        // Relaxation ladder
        if (matchedBooks.Count == 0 && keywords.Count > 1)
        {
            foreach (var kw in keywords.OrderByDescending(k => k.Length).Take(3))
            {
                matchedBooks = await QueryFilteredBooksAsync(
                    kw, categoryId, departmentId, listingType, intent.MinPrice, intent.MaxPrice, requestedCondition, sort);
                if (matchedBooks.Count > 0)
                {
                    appliedFilters.Add($"Relaxed keyword to \"{kw}\"");
                    searchTerm = kw;
                    break;
                }
            }
        }

        if (matchedBooks.Count == 0 && !string.IsNullOrWhiteSpace(searchTerm) && categoryId.HasValue)
        {
            matchedBooks = await QueryFilteredBooksAsync(
                null, categoryId, departmentId, listingType, intent.MinPrice, intent.MaxPrice, requestedCondition, sort);
            if (matchedBooks.Count > 0)
            {
                appliedFilters.Add("Relaxed keyword match (kept category)");
                searchTerm = null;
            }
        }

        if (matchedBooks.Count == 0 && departmentId.HasValue)
        {
            matchedBooks = await QueryFilteredBooksAsync(
                searchTerm, categoryId, null, listingType, intent.MinPrice, intent.MaxPrice, requestedCondition, sort);
            if (matchedBooks.Count > 0)
            {
                appliedFilters.Add("Relaxed department filter");
                departmentId = null;
            }
        }

        var topBooks = matchedBooks.Take(6).Select(b => new AssistantBookItem
        {
            BookId = b.BookId,
            Title = b.Title,
            Author = b.Author,
            Price = b.Price,
            ExchangeType = b.ExchangeType,
            Condition = b.Condition,
            CategoryName = b.Category?.Name ?? "General",
            DepartmentName = b.Department?.Name,
            ImageUrl = b.ImageUrl,
            IsExclusive = b.IsExclusive
        }).ToList();

        // Build browse URL
        var browseUrl = BuildBrowseUrl(searchTerm, categoryId, departmentId, listingType, intent.MinPrice, intent.MaxPrice, requestedCondition, sort);

        // Generate friendly grounded reply
        string reply;
        if (_geminiClient.IsConfigured)
        {
            var booksJson = JsonSerializer.Serialize(topBooks.Select(b => new
            {
                b.Title,
                b.Author,
                PriceBDT = b.Price,
                Type = b.ExchangeType.ToString(),
                Condition = b.Condition.ToString(),
                b.CategoryName
            }));

            var replySys = "You are CampusBook's helpful university book finder assistant in Bangladesh. " +
                           "Answer in 2 to 4 friendly, concise sentences. ONLY mention books from the provided JSON list; NEVER invent books. " +
                           "Cite prices in ৳ and mention condition. If the list is empty, warmly suggest relaxing the budget, condition, or trying a Wanted-Book post.";

            var replyPrompt = $"Student request: {cleanMessage}\nMatching books from server: {booksJson}";
            var aiReply = await _geminiClient.GenerateAsync(replySys, replyPrompt, jsonResponse: false, temperature: 0.4f, ct: ct);
            if (!string.IsNullOrWhiteSpace(aiReply))
            {
                reply = aiReply;
                usedAi = true;
            }
            else
            {
                reply = BuildFallbackReply(topBooks);
            }
        }
        else
        {
            reply = BuildFallbackReply(topBooks);
        }

        return new BookAssistantResponse
        {
            Reply = reply,
            UsedAi = usedAi,
            Books = topBooks,
            AppliedFilters = appliedFilters,
            BrowseUrl = browseUrl
        };
    }

    private async Task<List<Book>> QueryFilteredBooksAsync(
        string? searchTerm,
        int? categoryId,
        int? departmentId,
        ExchangeType? listingType,
        decimal? minPrice,
        decimal? maxPrice,
        BookCondition? requestedCondition,
        string sort)
    {
        var (books, _) = await _bookRepository.GetCatalogueBooksAsync(
            searchTerm,
            categoryId,
            departmentId,
            condition: null,
            exchangeType: listingType,
            minPrice: minPrice,
            maxPrice: maxPrice,
            sortBy: sort,
            pageIndex: 1,
            pageSize: 24);

        var list = books.ToList();
        if (requestedCondition.HasValue)
        {
            // "requested or better": New=1, Good=2, Fair=3, Poor=4
            list = list.Where(b => (int)b.Condition <= (int)requestedCondition.Value).ToList();
        }
        return list;
    }

    private static string BuildFallbackReply(List<AssistantBookItem> books)
    {
        if (books.Count == 0)
        {
            return "I couldn't find an exact match in the current catalogue. Try widening your budget or condition, or publish a Wanted-Book post so classmates with that textbook can reach out.";
        }

        var first = books[0];
        var priceText = first.ExchangeType == ExchangeType.Exchange
            ? "available for Exchange"
            : $"৳{first.Price:N0} ({first.ExchangeType})";

        return books.Count == 1
            ? $"I found 1 matching book: \"{first.Title}\" by {first.Author} ({first.Condition} condition, {priceText}). Click the card below to inspect details or send a request."
            : $"I found {books.Count} matching books in CampusBook, led by \"{first.Title}\" by {first.Author} ({first.Condition} condition, {priceText}). Browse the picks below or open the full filtered list.";
    }

    private static string BuildBrowseUrl(
        string? searchTerm,
        int? categoryId,
        int? departmentId,
        ExchangeType? listingType,
        decimal? minPrice,
        decimal? maxPrice,
        BookCondition? condition,
        string? sort)
    {
        var qs = new List<string>();
        if (!string.IsNullOrWhiteSpace(searchTerm)) qs.Add($"SearchTerm={Uri.EscapeDataString(searchTerm)}");
        if (categoryId.HasValue) qs.Add($"CategoryId={categoryId.Value}");
        if (departmentId.HasValue) qs.Add($"DepartmentId={departmentId.Value}");
        if (listingType.HasValue) qs.Add($"ExchangeType={listingType.Value}");
        if (minPrice.HasValue) qs.Add($"MinPrice={minPrice.Value}");
        if (maxPrice.HasValue) qs.Add($"MaxPrice={maxPrice.Value}");
        if (condition.HasValue) qs.Add($"Condition={condition.Value}");
        if (!string.IsNullOrWhiteSpace(sort)) qs.Add($"SortBy={Uri.EscapeDataString(sort)}");

        var basePath = "/" + UrlRewrite.Books.Catalogue.TrimStart('/');
        return qs.Count > 0 ? $"{basePath}?{string.Join("&", qs)}" : basePath;
    }

    [GeneratedRegex(@"(?:under|below|less\s+than|max|within|<=?)\s*(?:৳|tk\.?|taka|bdt)?\s*(\d+(?:\.\d+)?)", RegexOptions.IgnoreCase)]
    private static partial Regex MaxPriceRegex();

    [GeneratedRegex(@"(?:above|over|more\s+than|min|>=?)\s*(?:৳|tk\.?|taka|bdt)?\s*(\d+(?:\.\d+)?)", RegexOptions.IgnoreCase)]
    private static partial Regex MinPriceRegex();

    private static ParsedBookIntent ParseIntentFallback(
        string message,
        List<BookCategory> categories,
        List<Department> departments)
    {
        var intent = new ParsedBookIntent();
        var working = message;

        var maxMatch = MaxPriceRegex().Match(working);
        if (maxMatch.Success && decimal.TryParse(maxMatch.Groups[1].Value, out var maxP))
        {
            intent.MaxPrice = maxP;
            working = working.Replace(maxMatch.Value, " ");
        }

        var minMatch = MinPriceRegex().Match(working);
        if (minMatch.Success && decimal.TryParse(minMatch.Groups[1].Value, out var minP))
        {
            intent.MinPrice = minP;
            working = working.Replace(minMatch.Value, " ");
        }

        var hasExchange = Regex.IsMatch(working, @"\b(exchange|swap|trade)\b", RegexOptions.IgnoreCase);
        var hasSale = Regex.IsMatch(working, @"\b(buy|sale|purchase|sell)\b", RegexOptions.IgnoreCase);
        var hasAuction = Regex.IsMatch(working, @"\b(auction|bid|exclusive)\b", RegexOptions.IgnoreCase);

        if (hasAuction) intent.ListingType = nameof(ExchangeType.ExclusiveAuction);
        else if (hasExchange && !hasSale) intent.ListingType = nameof(ExchangeType.Exchange);
        else if (hasSale && !hasExchange) intent.ListingType = nameof(ExchangeType.Sale);

        if (Regex.IsMatch(working, @"\bnew\b", RegexOptions.IgnoreCase)) intent.Condition = nameof(BookCondition.New);
        else if (Regex.IsMatch(working, @"\bgood\b", RegexOptions.IgnoreCase)) intent.Condition = nameof(BookCondition.Good);
        else if (Regex.IsMatch(working, @"\bfair\b", RegexOptions.IgnoreCase)) intent.Condition = nameof(BookCondition.Fair);
        else if (Regex.IsMatch(working, @"\bpoor\b", RegexOptions.IgnoreCase)) intent.Condition = nameof(BookCondition.Poor);

        // Strip intent noise words before keyword extraction
        var cleaned = Regex.Replace(
            working,
            @"\b(exchange|swap|trade|buy|sale|purchase|sell|auction|bid|exclusive|option|condition|new|good|fair|poor|taka|tk|bdt|or|which|and)\b",
            " ",
            RegexOptions.IgnoreCase);

        var tokens = SemanticTextMatcher.Tokenize(cleaned).Where(t => !decimal.TryParse(t, out _)).ToList();
        intent.Keywords = tokens;

        // Best category match via SemanticTextMatcher
        BookCategory? bestCat = null;
        double bestCatScore = 0.5;
        foreach (var cat in categories)
        {
            var score = SemanticTextMatcher.Score(message, cat.Name, new[] { cat.Name }, cat.Description);
            if (score > bestCatScore)
            {
                bestCatScore = score;
                bestCat = cat;
            }
        }
        intent.Category = bestCat?.Name;

        // Best department match
        Department? bestDept = null;
        double bestDeptScore = 0.8;
        foreach (var dept in departments)
        {
            var score = SemanticTextMatcher.Score(message, dept.Name, new[] { dept.Code, dept.Name }, null);
            if (score > bestDeptScore)
            {
                bestDeptScore = score;
                bestDept = dept;
            }
        }
        intent.Department = bestDept?.Name;

        return intent;
    }

    // -------------------------------------------------------------------------
    // 2. Auto Category & Department Classification on Book Publish
    // -------------------------------------------------------------------------
    public async Task<ClassificationSuggestion> SuggestClassificationAsync(ClassificationRequest request, CancellationToken ct = default)
    {
        var combined = $"{request.Title} {request.Author} {request.Description}".Trim();
        if (combined.Length > 1500)
        {
            combined = combined[..1500];
        }

        if (string.IsNullOrWhiteSpace(combined))
        {
            return new ClassificationSuggestion
            {
                Confidence = "low",
                Reason = "Enter a book title or description first.",
                UsedAi = false
            };
        }

        var cacheKey = "ai:classify:" + ComputeSha256(combined.ToLowerInvariant());
        if (_cache.TryGetValue(cacheKey, out ClassificationSuggestion? cached) && cached != null)
        {
            return cached;
        }

        var categories = (await _lookupRepository.GetAllCategoriesAsync()).Where(c => c.IsActive).ToList();
        var departments = (await _lookupRepository.GetAllDepartmentsAsync()).Where(d => d.IsActive).ToList();

        ClassificationSuggestion? suggestion = null;

        if (_geminiClient.IsConfigured)
        {
            var catLines = string.Join("\n", categories.Select(c => $"{c.CategoryId}: {c.Name} — {c.Description ?? ""}"));
            var deptLines = string.Join("\n", departments.Select(d => $"{d.DepartmentId}: {d.Name} ({d.Code})"));

            var sysPrompt = $$"""
                You classify university textbooks into the single most relevant Category and Department from the provided CampusBook lists.
                Return ONLY valid JSON:
                {"categoryId":int|null,"departmentId":int|null,"confidence":"high"|"medium"|"low","reason":string}
                Active Categories:
                {{catLines}}

                Active Departments:
                {{deptLines}}

                Rules:
                - Choose ONLY IDs from the lists above, or null if none fit.
                - Keep reason under 18 words.
                """;

            var raw = await _geminiClient.GenerateAsync(sysPrompt, combined, jsonResponse: true, temperature: 0.1f, ct: ct);
            var parsed = AiJson.TryParseJson<AiClassificationDto>(raw);
            if (parsed != null)
            {
                var validCat = parsed.CategoryId.HasValue
                    ? categories.FirstOrDefault(c => c.CategoryId == parsed.CategoryId.Value)
                    : null;
                var validDept = parsed.DepartmentId.HasValue
                    ? departments.FirstOrDefault(d => d.DepartmentId == parsed.DepartmentId.Value)
                    : null;

                if (validCat != null || validDept != null)
                {
                    var conf = parsed.Confidence?.ToLowerInvariant() is "high" or "medium" or "low"
                        ? parsed.Confidence.ToLowerInvariant()
                        : "medium";
                    suggestion = new ClassificationSuggestion
                    {
                        CategoryId = validCat?.CategoryId,
                        CategoryName = validCat?.Name,
                        DepartmentId = validDept?.DepartmentId,
                        DepartmentName = validDept?.Name,
                        Confidence = conf,
                        Reason = string.IsNullOrWhiteSpace(parsed.Reason) ? "Matched from book title and description." : parsed.Reason.Trim(),
                        UsedAi = true
                    };
                }
            }
        }

        if (suggestion == null)
        {
            suggestion = ClassifyFallback(combined, categories, departments);
        }

        _cache.Set(cacheKey, suggestion, TimeSpan.FromMinutes(10));
        return suggestion;
    }

    private static ClassificationSuggestion ClassifyFallback(
        string text,
        List<BookCategory> categories,
        List<Department> departments)
    {
        BookCategory? bestCat = null;
        double bestCatScore = 0;
        foreach (var cat in categories)
        {
            var s = SemanticTextMatcher.Score(text, cat.Name, new[] { cat.Name }, cat.Description);
            if (s > bestCatScore)
            {
                bestCatScore = s;
                bestCat = cat;
            }
        }

        Department? bestDept = null;
        double bestDeptScore = 0;
        foreach (var dept in departments)
        {
            var s = SemanticTextMatcher.Score(text, dept.Name, new[] { dept.Code, dept.Name }, null);
            if (s > bestDeptScore)
            {
                bestDeptScore = s;
                bestDept = dept;
            }
        }

        var finalCat = bestCatScore >= 0.4 ? bestCat : null;
        var finalDept = bestDeptScore >= 0.4 ? bestDept : null;
        var topScore = Math.Max(bestCatScore, bestDeptScore);
        var confidence = topScore > 1.5 ? "high" : (topScore > 0.7 ? "medium" : "low");

        return new ClassificationSuggestion
        {
            CategoryId = finalCat?.CategoryId,
            CategoryName = finalCat?.Name,
            DepartmentId = finalDept?.DepartmentId,
            DepartmentName = finalDept?.Name,
            Confidence = confidence,
            Reason = (finalCat != null || finalDept != null)
                ? "Matched keywords against CampusBook categories and departments."
                : "No strong automatic match found — please select manually.",
            UsedAi = false
        };
    }

    // -------------------------------------------------------------------------
    // 3. Admin AI Analytics Summary
    // -------------------------------------------------------------------------
    public async Task<AdminAiInsightsViewModel> GetAdminInsightsAsync(bool forceRefresh = false, CancellationToken ct = default)
    {
        if (!forceRefresh && _cache.TryGetValue(AdminInsightsCacheKey, out AdminAiInsightsViewModel? cached) && cached != null)
        {
            return cached;
        }

        var analytics = await _adminFacade.GetAnalyticsAsync();
        var aggregates = await _adminRepository.GetAiInsightAggregatesAsync(DateTime.UtcNow.AddMonths(-6));

        var snapshot = new
        {
            analytics.TotalStudents,
            analytics.VerifiedStudents,
            analytics.SuspendedStudents,
            analytics.TotalBooks,
            analytics.CompletedSales,
            analytics.CompletedExchanges,
            analytics.ExclusiveAuctionsCount,
            analytics.ActiveExclusiveAuctionsCount,
            analytics.TotalSoldRevenue,
            analytics.PaidPaymentsCount,
            analytics.TotalPaidOnlineVolume,
            analytics.TotalRequests,
            analytics.AcceptedRequests,
            analytics.RejectedRequests,
            analytics.CancelledRequests,
            analytics.TotalReports,
            analytics.ResolvedReports,
            analytics.PaymentMethodBreakdown,
            analytics.MonthlySoldRevenue,
            analytics.MonthlySoldCount,
            analytics.MonthlyExchangeCount,
            TopSellers = analytics.TopRankedUsers.Take(5).Select(u => new
            {
                u.FullName,
                u.Department,
                u.BooksSold,
                u.BooksExchanged,
                u.TotalRevenueEarned
            }),
            aggregates.CategoryMetrics,
            aggregates.DepartmentSellerMetrics,
            aggregates.ExchangeTypeMetrics,
            aggregates.TopRequestedBooks
        };

        AdminAiInsightsViewModel? result = null;

        if (_geminiClient.IsConfigured)
        {
            var sysPrompt = """
                You are a marketplace data analyst for CampusBook, a university used-book platform in Bangladesh.
                Use ONLY the provided numbers; cite concrete figures; currency is ৳.
                Return ONLY valid JSON matching this schema:
                {"headline":string,"summary":string,"topPerformers":[string],"fallingBehind":[string],"userSegments":[string],"recommendations":[string],"risks":[string]}
                Keep each list to at most 5 short, actionable bullets. Do not invent metrics.
                """;

            var prompt = "Marketplace analytics snapshot:\n" + JsonSerializer.Serialize(snapshot);
            var raw = await _geminiClient.GenerateAsync(sysPrompt, prompt, jsonResponse: true, temperature: 0.3f, ct: ct);
            var parsed = AiJson.TryParseJson<AdminAiInsightsViewModel>(raw);
            if (parsed != null && !string.IsNullOrWhiteSpace(parsed.Headline))
            {
                parsed.UsedAi = true;
                parsed.GeneratedAtUtc = DateTime.UtcNow;
                parsed.TopPerformers = parsed.TopPerformers.Take(5).ToList();
                parsed.FallingBehind = parsed.FallingBehind.Take(5).ToList();
                parsed.UserSegments = parsed.UserSegments.Take(5).ToList();
                parsed.Recommendations = parsed.Recommendations.Take(5).ToList();
                parsed.Risks = parsed.Risks.Take(5).ToList();
                result = parsed;
            }
        }

        result ??= BuildFallbackInsights(analytics, aggregates);

        _cache.Set(AdminInsightsCacheKey, result, TimeSpan.FromMinutes(30));
        return result;
    }

    private static AdminAiInsightsViewModel BuildFallbackInsights(
        ViewModels.Admin.AnalyticsDashboardViewModel analytics,
        AiInsightAggregates aggregates)
    {
        var topPerformers = new List<string>();
        var fallingBehind = new List<string>();
        var userSegments = new List<string>();
        var recommendations = new List<string>();
        var risks = new List<string>();

        var topCat = aggregates.CategoryMetrics
            .OrderByDescending(c => c.SoldCount + c.ExchangedCount)
            .ThenByDescending(c => c.TotalListings)
            .FirstOrDefault();

        if (topCat != null && topCat.TotalListings > 0)
        {
            topPerformers.Add($"{topCat.Name} leads with {topCat.TotalListings} listings ({topCat.SoldCount} sold, {topCat.ExchangedCount} exchanged).");
        }

        var topSeller = analytics.TopRankedUsers.FirstOrDefault();
        if (topSeller != null)
        {
            topPerformers.Add($"Top student seller: {topSeller.FullName} ({topSeller.Department}) — {topSeller.BooksSold} sold, {topSeller.BooksExchanged} exchanged (৳{topSeller.TotalRevenueEarned:N0}).");
        }

        if (aggregates.TopRequestedBooks.Count > 0)
        {
            var hot = aggregates.TopRequestedBooks[0];
            topPerformers.Add($"Highest demand title: \"{hot.Title}\" ({hot.RequestCount} requests).");
        }

        var staleCats = aggregates.CategoryMetrics
            .Where(c => c.StaleListings > 0)
            .OrderByDescending(c => (double)c.StaleListings / Math.Max(1, c.TotalListings))
            .Take(3)
            .ToList();

        foreach (var sc in staleCats)
        {
            fallingBehind.Add($"{sc.Name}: {sc.StaleListings} of {sc.TotalListings} listings have been idle 30+ days with zero requests.");
        }

        var zeroSaleCats = aggregates.CategoryMetrics
            .Where(c => c.TotalListings > 0 && c.SoldCount == 0 && c.ExchangedCount == 0)
            .Take(2)
            .ToList();
        foreach (var zc in zeroSaleCats)
        {
            if (fallingBehind.Count < 4)
            {
                fallingBehind.Add($"{zc.Name} has {zc.TotalListings} listings but 0 completed transactions yet.");
            }
        }

        var verifyRate = analytics.TotalStudents > 0
            ? Math.Round(100.0 * analytics.VerifiedStudents / analytics.TotalStudents, 1)
            : 0;
        userSegments.Add($"Verified students: {analytics.VerifiedStudents}/{analytics.TotalStudents} ({verifyRate}%).");

        var topDept = aggregates.DepartmentSellerMetrics.FirstOrDefault();
        if (topDept != null)
        {
            userSegments.Add($"Most active seller department: {topDept.DepartmentName} ({topDept.ActiveSellers} sellers, {topDept.CompletedTransactions} completed trades).");
        }

        if (analytics.TotalRequests > 0)
        {
            var cancelRate = Math.Round(100.0 * analytics.CancelledRequests / analytics.TotalRequests, 1);
            var acceptRate = Math.Round(100.0 * analytics.AcceptedRequests / analytics.TotalRequests, 1);
            if (cancelRate >= 25)
            {
                risks.Add($"Elevated request cancellation rate: {cancelRate}% ({analytics.CancelledRequests}/{analytics.TotalRequests}).");
            }
            if (acceptRate < 30)
            {
                risks.Add($"Low request acceptance rate ({acceptRate}%): owners may need faster notification follow-ups.");
            }
        }

        if (analytics.TotalReports > analytics.ResolvedReports)
        {
            risks.Add($"{analytics.TotalReports - analytics.ResolvedReports} unresolved abuse report(s) pending moderation review.");
        }

        if (staleCats.Count > 0)
        {
            recommendations.Add($"Promote stale {staleCats[0].Name} listings or suggest price adjustments / exchange options.");
        }
        if (analytics.TotalStudents > analytics.VerifiedStudents)
        {
            recommendations.Add($"Review {analytics.TotalStudents - analytics.VerifiedStudents} unverified student account(s) to boost buyer trust.");
        }
        recommendations.Add("Encourage Exclusive Auctions for high-demand course books to increase student engagement.");

        var headline = analytics.CompletedSales + analytics.CompletedExchanges > 0
            ? $"৳{analytics.TotalSoldRevenue:N0} in completed sales across {analytics.CompletedSales} sales & {analytics.CompletedExchanges} exchanges"
            : $"{analytics.TotalBooks} books listed by {analytics.TotalStudents} students — ready to accelerate trades";

        var summary = $"CampusBook currently tracks {analytics.TotalStudents} students ({verifyRate}% verified), " +
                      $"{analytics.TotalBooks} book listings, {analytics.CompletedSales} completed sales (৳{analytics.TotalSoldRevenue:N0}), " +
                      $"and {analytics.CompletedExchanges} completed exchanges.";

        return new AdminAiInsightsViewModel
        {
            Headline = headline,
            Summary = summary,
            TopPerformers = topPerformers,
            FallingBehind = fallingBehind,
            UserSegments = userSegments,
            Recommendations = recommendations,
            Risks = risks,
            UsedAi = false,
            GeneratedAtUtc = DateTime.UtcNow
        };
    }

    private static string ComputeSha256(string input)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes);
    }

    private sealed class ParsedBookIntent
    {
        public List<string>? Keywords { get; set; }
        public string? Category { get; set; }
        public string? Department { get; set; }
        public decimal? MinPrice { get; set; }
        public decimal? MaxPrice { get; set; }
        public string? ListingType { get; set; }
        public string? Condition { get; set; }
        public string? Sort { get; set; }
    }

    private sealed class AiClassificationDto
    {
        public int? CategoryId { get; set; }
        public int? DepartmentId { get; set; }
        public string? Confidence { get; set; }
        public string? Reason { get; set; }
    }
}
