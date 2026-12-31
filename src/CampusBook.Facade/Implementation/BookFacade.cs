using CampusBook.DataAccess.Interface;
using CampusBook.Entities;
using CampusBook.Facade.Common;
using CampusBook.Facade.Interface;
using CampusBook.Facade.Services;
using CampusBook.Facade.ViewModels.Books;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Logging;

namespace CampusBook.Facade.Implementation;

public class BookFacade : IBookFacade
{
    private readonly IBookRepository _bookRepository;
    private readonly IBookRequestRepository _requestRepository;
    private readonly ILookupRepository _lookupRepository;
    private readonly IFileStorageService _fileStorageService;
    private readonly IWantedBookRepository _wantedBookRepository;
    private readonly INotificationRepository _notificationRepository;
    private readonly ILogger<BookFacade> _logger;

    public BookFacade(
        IBookRepository bookRepository,
        IBookRequestRepository requestRepository,
        ILookupRepository lookupRepository,
        IFileStorageService fileStorageService,
        IWantedBookRepository wantedBookRepository,
        INotificationRepository notificationRepository,
        ILogger<BookFacade> logger)
    {
        _bookRepository = bookRepository;
        _requestRepository = requestRepository;
        _lookupRepository = lookupRepository;
        _fileStorageService = fileStorageService;
        _wantedBookRepository = wantedBookRepository;
        _notificationRepository = notificationRepository;
        _logger = logger;
    }

    public async Task<BookFilterViewModel> GetCatalogueAsync(BookFilterViewModel filter)
    {
        await _bookRepository.FinalizeExpiredAuctionsAsync();

        filter.PageIndex = Math.Max(1, filter.PageIndex);
        filter.PageSize = filter.PageSize <= 0 ? 9 : filter.PageSize;

        var (books, totalCount) = await _bookRepository.GetCatalogueBooksAsync(
            filter.SearchTerm,
            filter.CategoryId,
            filter.DepartmentId,
            filter.Condition,
            filter.ExchangeType,
            filter.MinPrice,
            filter.MaxPrice,
            filter.SortBy,
            filter.PageIndex,
            filter.PageSize);

        var bookItems = books.Select(MapToItemViewModel).ToList();

        filter.Books = new PaginatedList<BookItemViewModel>(bookItems, totalCount, filter.PageIndex, filter.PageSize);
        if (filter.PageIndex == 1 && !filter.ExchangeType.HasValue)
        {
            filter.ExclusiveBooks = await LoadActiveExclusiveBooksAsync(6);
        }
        filter.Categories = await GetCategoriesDropdownAsync(filter.CategoryId);
        filter.Departments = await GetDepartmentsDropdownAsync(filter.DepartmentId);

        return filter;
    }

    public async Task<List<BookItemViewModel>> GetActiveExclusiveBooksAsync(int take = 6)
    {
        await _bookRepository.FinalizeExpiredAuctionsAsync();
        return await LoadActiveExclusiveBooksAsync(take);
    }

    private async Task<List<BookItemViewModel>> LoadActiveExclusiveBooksAsync(int take)
    {
        var exclusive = await _bookRepository.GetActiveExclusiveBooksAsync(take);
        return exclusive.Select(MapToItemViewModel).ToList();
    }

    private static BookItemViewModel MapToItemViewModel(Book b) => new()
    {
        BookId = b.BookId,
        Title = b.Title,
        Author = b.Author,
        CategoryName = b.Category?.Name ?? "General",
        DepartmentName = b.Department?.Name,
        Condition = b.Condition,
        ExchangeType = b.ExchangeType,
        Price = b.Price,
        ImageUrl = b.ImageUrl,
        OwnerId = b.OwnerId,
        OwnerName = b.Owner?.FullName ?? "Student",
        Status = b.Status,
        CreatedAt = b.CreatedAt,
        IsExclusive = b.IsExclusive,
        AuctionEndsAt = b.AuctionEndsAt,
        CurrentHighestBid = b.CurrentHighestBid,
        HighestBidderName = b.HighestBidder?.FullName,
        BidCount = b.Bids?.Count ?? 0,
        AuctionFinalized = b.AuctionFinalized
    };

    public async Task<BookDetailsViewModel?> GetBookDetailsAsync(int bookId, int? currentUserId)
    {
        await _bookRepository.FinalizeExpiredAuctionsAsync();

        var book = await _bookRepository.GetBookDetailsAsync(bookId);
        if (book == null) return null;

        var hasActiveRequest = false;
        var isOwner = false;

        if (currentUserId.HasValue)
        {
            isOwner = book.OwnerId == currentUserId.Value;
            if (!isOwner)
            {
                hasActiveRequest = await _requestRepository.HasActiveRequestAsync(bookId, currentUserId.Value);
            }
        }

        return new BookDetailsViewModel
        {
            BookId = book.BookId,
            Title = book.Title,
            Author = book.Author,
            Isbn = book.Isbn,
            Edition = book.Edition,
            CourseCode = book.CourseCode,
            CategoryName = book.Category?.Name ?? "General",
            DepartmentName = book.Department?.Name,
            Condition = book.Condition,
            ExchangeType = book.ExchangeType,
            Price = book.Price,
            Description = book.Description,
            ImageUrl = book.ImageUrl,
            Status = book.Status,
            CreatedAt = book.CreatedAt,
            UpdatedAt = book.UpdatedAt,
            OwnerId = book.OwnerId,
            OwnerName = book.Owner?.FullName ?? "Unknown",
            OwnerDepartment = book.Owner?.StudentProfile?.Department ?? "Student",
            OwnerBatch = book.Owner?.StudentProfile?.Batch ?? "Intake",
            IsViewerAuthenticated = currentUserId.HasValue,
            IsOwner = isOwner,
            HasActiveRequest = hasActiveRequest,
            IsExclusive = book.IsExclusive,
            AuctionEndsAt = book.AuctionEndsAt,
            CurrentHighestBid = book.CurrentHighestBid,
            HighestBidderId = book.HighestBidderId,
            HighestBidderName = book.HighestBidder?.FullName,
            AuctionFinalized = book.AuctionFinalized,
            Bids = book.Bids
                .OrderByDescending(bid => bid.Amount)
                .ThenByDescending(bid => bid.CreatedAt)
                .Select(bid => new BookBidViewModel
                {
                    BidId = bid.BidId,
                    BidderId = bid.BidderId,
                    BidderName = bid.Bidder?.FullName ?? "Student",
                    Amount = bid.Amount,
                    CreatedAt = bid.CreatedAt
                })
                .ToList()
        };
    }

    public async Task<ServiceResult> PlaceBidAsync(int bookId, int bidderId, decimal bidAmount)
    {
        await _bookRepository.FinalizeExpiredAuctionsAsync();

        var book = await _bookRepository.GetBookDetailsAsync(bookId);
        if (book == null)
        {
            return ServiceResult.Fail("Book listing not found.");
        }

        if (!book.IsExclusive || book.ExchangeType != ExchangeType.ExclusiveAuction)
        {
            return ServiceResult.Fail("This book is not an Exclusive Auction listing.");
        }

        if (book.OwnerId == bidderId)
        {
            return ServiceResult.Fail("You cannot place a bid on your own exclusive book.");
        }

        if (book.AuctionFinalized || book.Status != BookStatus.Available || !book.AuctionEndsAt.HasValue || book.AuctionEndsAt.Value <= DateTime.UtcNow)
        {
            return ServiceResult.Fail("This auction has already ended.");
        }

        if (book.CurrentHighestBid.HasValue)
        {
            if (bidAmount <= book.CurrentHighestBid.Value)
            {
                return ServiceResult.Fail($"Your bid must be higher than the current highest bid of ৳{book.CurrentHighestBid.Value:N0}.");
            }
        }
        else if (bidAmount < book.Price)
        {
            return ServiceResult.Fail($"Your bid must be at least the base price of ৳{book.Price:N0}.");
        }

        var previousHighestBidderId = book.HighestBidderId;
        var now = DateTime.UtcNow;

        await _bookRepository.AddBidAsync(new BookBid
        {
            BookId = bookId,
            BidderId = bidderId,
            Amount = bidAmount,
            CreatedAt = now
        });

        book.CurrentHighestBid = bidAmount;
        book.HighestBidderId = bidderId;
        book.UpdatedAt = now;
        await _bookRepository.UpdateAsync(book);

        // Notify previous highest bidder if outbid
        if (previousHighestBidderId.HasValue && previousHighestBidderId.Value != bidderId)
        {
            await _notificationRepository.AddAsync(new Notification
            {
                UserId = previousHighestBidderId.Value,
                Title = "You've Been Outbid!",
                Message = $"Another student placed a higher bid of ৳{bidAmount:N0} on \"{book.Title}\". Bid again before the auction closes!",
                Type = NotificationType.General,
                RelatedEntityType = "Book",
                RelatedEntityId = book.BookId,
                NavigationUrl = $"/books/details/{book.BookId}",
                CreatedAt = now
            });
        }

        // Notify book owner of new highest bid
        await _notificationRepository.AddAsync(new Notification
        {
            UserId = book.OwnerId,
            Title = "New Bid on Your Exclusive Book",
            Message = $"A new highest bid of ৳{bidAmount:N0} was placed on \"{book.Title}\".",
            Type = NotificationType.General,
            RelatedEntityType = "Book",
            RelatedEntityId = book.BookId,
            NavigationUrl = $"/books/details/{book.BookId}",
            CreatedAt = now
        });

        _logger.LogInformation("User {BidderId} placed bid of {Amount} on Exclusive Book {BookId}", bidderId, bidAmount, bookId);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult<int>> CreateBookAsync(int ownerId, BookCreateViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        // Pricing & Auction business rules
        var isExclusive = model.ExchangeType == ExchangeType.ExclusiveAuction;
        DateTime? auctionEndsAt = null;

        if (model.ExchangeType == ExchangeType.Donation)
        {
            return ServiceResult<int>.Fail("Donation listings are no longer supported. Please list your book for Sale, Exchange, or Exclusive Auction.");
        }
        else if (model.ExchangeType == ExchangeType.Exchange)
        {
            model.Price = 0;
        }
        else if (model.ExchangeType == ExchangeType.Sale && model.Price < 0)
        {
            return ServiceResult<int>.Fail("Sale price cannot be negative.");
        }
        else if (isExclusive)
        {
            if (model.Price <= 0)
            {
                return ServiceResult<int>.Fail("Exclusive auction listings require a base price greater than ৳0.");
            }
            var totalMinutes = (model.AuctionDurationDays * 1440) + (model.AuctionDurationHours * 60) + model.AuctionDurationMinutes;
            if (totalMinutes < 1 || totalMinutes > 43200)
            {
                return ServiceResult<int>.Fail("Auction duration must be between 1 minute and 30 days.");
            }
            auctionEndsAt = DateTime.UtcNow.AddMinutes(totalMinutes);
        }

        // Validate Category exists
        var category = await _lookupRepository.GetCategoryByIdAsync(model.CategoryId);
        if (category == null)
        {
            return ServiceResult<int>.Fail("Selected category does not exist.");
        }

        // Image upload handling
        string? imageUrl = null;
        if (model.Image != null)
        {
            if (!_fileStorageService.IsValidImage(model.Image, out var imageError))
            {
                return ServiceResult<int>.Fail(imageError ?? "Invalid book image.");
            }
            imageUrl = await _fileStorageService.SaveFileAsync(model.Image, "books");
        }

        var book = new Book
        {
            Title = model.Title.Trim(),
            Author = model.Author.Trim(),
            Isbn = string.IsNullOrWhiteSpace(model.Isbn) ? null : model.Isbn.Trim(),
            Edition = string.IsNullOrWhiteSpace(model.Edition) ? null : model.Edition.Trim(),
            CourseCode = string.IsNullOrWhiteSpace(model.CourseCode) ? null : model.CourseCode.Trim(),
            CategoryId = model.CategoryId,
            DepartmentId = model.DepartmentId > 0 ? model.DepartmentId : null,
            Condition = model.Condition,
            ExchangeType = model.ExchangeType,
            Price = model.Price,
            Description = model.Description.Trim(),
            ImageUrl = imageUrl,
            OwnerId = ownerId,
            Status = BookStatus.Available,
            IsExclusive = isExclusive,
            AuctionEndsAt = auctionEndsAt,
            AuctionFinalized = false,
            CreatedAt = DateTime.UtcNow
        };

        await _bookRepository.AddAsync(book);
        _logger.LogInformation("Student {OwnerId} published book {BookId} ({Title})", ownerId, book.BookId, book.Title);

        // Check for matching active wanted books and notify owners
        try
        {
            var matches = await _wantedBookRepository.FindMatchesForListingAsync(
                book.Title, book.Author, book.Isbn, book.CategoryId, book.Price, book.ExchangeType);

            foreach (var match in matches)
            {
                if (match.UserId != ownerId)
                {
                    await _notificationRepository.AddAsync(new Notification
                    {
                        UserId = match.UserId,
                        Title = "Wanted Book Match Found! 📚",
                        Message = $"A student just listed \"{book.Title}\", which matches your active wanted book post!",
                        Type = NotificationType.WantedBookMatch,
                        RelatedEntityType = "Book",
                        RelatedEntityId = book.BookId,
                        NavigationUrl = $"/books/details/{book.BookId}",
                        CreatedAt = DateTime.UtcNow
                    });
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to notify matching wanted books for Book {BookId}", book.BookId);
        }

        return ServiceResult<int>.Ok(book.BookId);
    }

    public async Task<BookEditViewModel?> GetBookForEditAsync(int bookId, int ownerId)
    {
        var book = await _bookRepository.GetBookDetailsAsync(bookId);
        if (book == null || book.OwnerId != ownerId)
        {
            return null;
        }

        return new BookEditViewModel
        {
            BookId = book.BookId,
            Title = book.Title,
            Author = book.Author,
            Isbn = book.Isbn,
            Edition = book.Edition,
            CourseCode = book.CourseCode,
            CategoryId = book.CategoryId,
            DepartmentId = book.DepartmentId,
            Condition = book.Condition,
            ExchangeType = book.ExchangeType,
            Price = book.Price,
            Description = book.Description,
            ExistingImageUrl = book.ImageUrl,
            Status = book.Status,
            Categories = await GetCategoriesDropdownAsync(book.CategoryId),
            Departments = await GetDepartmentsDropdownAsync(book.DepartmentId)
        };
    }

    public async Task<ServiceResult> UpdateBookAsync(int ownerId, BookEditViewModel model)
    {
        ArgumentNullException.ThrowIfNull(model);

        var book = await _bookRepository.GetByIdAsync(model.BookId);
        if (book == null)
        {
            return ServiceResult.Fail("Book listing not found.");
        }

        // Ownership rule
        if (book.OwnerId != ownerId)
        {
            return ServiceResult.Fail("You are not authorized to edit this book listing.");
        }

        // Cannot edit if currently reserved
        if (book.Status == BookStatus.Reserved)
        {
            return ServiceResult.Fail("This book cannot be modified while it is reserved for an active exchange.");
        }

        // Pricing rules
        if (model.ExchangeType == ExchangeType.Donation)
        {
            return ServiceResult.Fail("Donation listings are no longer supported. Please list your book for Sale or Exchange.");
        }
        else if (model.ExchangeType == ExchangeType.Exchange)
        {
            model.Price = 0;
        }
        else if (model.ExchangeType == ExchangeType.Sale && model.Price < 0)
        {
            return ServiceResult.Fail("Sale price cannot be negative.");
        }

        // Handle image replacement if provided
        if (model.Image != null)
        {
            if (!_fileStorageService.IsValidImage(model.Image, out var imageError))
            {
                return ServiceResult.Fail(imageError ?? "Invalid book image.");
            }

            _fileStorageService.DeleteFile(book.ImageUrl);
            book.ImageUrl = await _fileStorageService.SaveFileAsync(model.Image, "books");
        }

        book.Title = model.Title.Trim();
        book.Author = model.Author.Trim();
        book.Isbn = string.IsNullOrWhiteSpace(model.Isbn) ? null : model.Isbn.Trim();
        book.Edition = string.IsNullOrWhiteSpace(model.Edition) ? null : model.Edition.Trim();
        book.CourseCode = string.IsNullOrWhiteSpace(model.CourseCode) ? null : model.CourseCode.Trim();
        book.CategoryId = model.CategoryId;
        book.DepartmentId = model.DepartmentId > 0 ? model.DepartmentId : null;
        book.Condition = model.Condition;
        book.ExchangeType = model.ExchangeType;
        book.Price = model.Price;
        book.Description = model.Description.Trim();
        book.UpdatedAt = DateTime.UtcNow;

        await _bookRepository.UpdateAsync(book);
        _logger.LogInformation("Updated book listing {BookId} by owner {OwnerId}", book.BookId, ownerId);

        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> DeactivateBookAsync(int bookId, int ownerId)
    {
        var book = await _bookRepository.GetByIdAsync(bookId);
        if (book == null)
        {
            return ServiceResult.Fail("Book listing not found.");
        }

        if (book.OwnerId != ownerId)
        {
            return ServiceResult.Fail("You are not authorized to deactivate this listing.");
        }

        if (book.Status == BookStatus.Reserved)
        {
            return ServiceResult.Fail("This listing cannot be deactivated while it is reserved for an active exchange.");
        }

        book.Status = BookStatus.Inactive;
        book.UpdatedAt = DateTime.UtcNow;
        await _bookRepository.UpdateAsync(book);

        _logger.LogInformation("Deactivated book listing {BookId} by owner {OwnerId}", bookId, ownerId);
        return ServiceResult.Ok();
    }

    public async Task<IEnumerable<BookItemViewModel>> GetUserBooksAsync(int userId)
    {
        var books = await _bookRepository.GetUserBooksAsync(userId);
        return books.Select(b => new BookItemViewModel
        {
            BookId = b.BookId,
            Title = b.Title,
            Author = b.Author,
            CategoryName = b.Category?.Name ?? "General",
            DepartmentName = b.Department?.Name,
            Condition = b.Condition,
            ExchangeType = b.ExchangeType,
            Price = b.Price,
            ImageUrl = b.ImageUrl,
            OwnerId = b.OwnerId,
            Status = b.Status,
            CreatedAt = b.CreatedAt
        });
    }

    public async Task<IEnumerable<SelectListItem>> GetUserAvailableBooksDropdownAsync(int userId, int? selectedBookId = null)
    {
        var books = await _bookRepository.GetUserAvailableBooksAsync(userId);
        return books.Select(b => new SelectListItem
        {
            Value = b.BookId.ToString(),
            Text = $"{b.Title} ({b.Condition})",
            Selected = selectedBookId.HasValue && selectedBookId.Value == b.BookId
        });
    }

    public async Task<IEnumerable<SelectListItem>> GetCategoriesDropdownAsync(int? selectedCategoryId = null)
    {
        var categories = await _lookupRepository.GetAllCategoriesAsync();
        return categories.Select(c => new SelectListItem
        {
            Value = c.CategoryId.ToString(),
            Text = c.Name,
            Selected = selectedCategoryId.HasValue && selectedCategoryId.Value == c.CategoryId
        });
    }

    public async Task<IEnumerable<SelectListItem>> GetDepartmentsDropdownAsync(int? selectedDepartmentId = null)
    {
        var departments = await _lookupRepository.GetAllDepartmentsAsync();
        return departments.Select(d => new SelectListItem
        {
            Value = d.DepartmentId.ToString(),
            Text = $"{d.Name} ({d.Code})",
            Selected = selectedDepartmentId.HasValue && selectedDepartmentId.Value == d.DepartmentId
        });
    }
}

