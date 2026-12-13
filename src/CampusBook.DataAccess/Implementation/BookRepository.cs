using CampusBook.DataAccess.Interface;
using CampusBook.Entities;
using Microsoft.EntityFrameworkCore;

namespace CampusBook.DataAccess.Implementation;

public class BookRepository : Repository<Book>, IBookRepository
{
    public BookRepository(ApplicationDbContext dbContext) : base(dbContext)
    {
    }

    public async Task<Book?> GetBookDetailsAsync(int bookId)
    {
        return await _dbContext.Books
            .Include(b => b.Category)
            .Include(b => b.Department)
            .Include(b => b.Owner)
                .ThenInclude(o => o.StudentProfile)
            .Include(b => b.HighestBidder)
            .Include(b => b.Bids)
                .ThenInclude(bid => bid.Bidder)
            .FirstOrDefaultAsync(b => b.BookId == bookId);
    }

    public async Task<IEnumerable<Book>> GetUserBooksAsync(int userId)
    {
        return await _dbContext.Books
            .Include(b => b.Category)
            .Include(b => b.Department)
            .Where(b => b.OwnerId == userId)
            .OrderByDescending(b => b.CreatedAt)
            .ToListAsync();
    }

    public async Task<IEnumerable<Book>> GetUserAvailableBooksAsync(int userId)
    {
        return await _dbContext.Books
            .Where(b => b.OwnerId == userId && b.Status == BookStatus.Available && b.ExchangeType != ExchangeType.Donation)
            .OrderBy(b => b.Title)
            .ToListAsync();
    }

    public async Task<(IEnumerable<Book> Items, int TotalCount)> GetCatalogueBooksAsync(
        string? searchTerm,
        int? categoryId,
        int? departmentId,
        BookCondition? condition,
        ExchangeType? exchangeType,
        decimal? minPrice,
        decimal? maxPrice,
        string? sortBy,
        int pageIndex,
        int pageSize)
    {
        IQueryable<Book> query = _dbContext.Books
            .Include(b => b.Category)
            .Include(b => b.Department)
            .Include(b => b.Owner)
            .Include(b => b.HighestBidder)
            .Include(b => b.Bids)
            .Where(b => b.Status == BookStatus.Available && b.ExchangeType != ExchangeType.Donation);

        // Search term
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            var term = searchTerm.Trim().ToLower();
            query = query.Where(b =>
                b.Title.ToLower().Contains(term) ||
                b.Author.ToLower().Contains(term) ||
                (b.Isbn != null && b.Isbn.ToLower().Contains(term)) ||
                (b.CourseCode != null && b.CourseCode.ToLower().Contains(term)));
        }

        // Category filter
        if (categoryId.HasValue && categoryId.Value > 0)
        {
            query = query.Where(b => b.CategoryId == categoryId.Value);
        }

        // Department filter
        if (departmentId.HasValue && departmentId.Value > 0)
        {
            query = query.Where(b => b.DepartmentId == departmentId.Value);
        }

        // Condition filter
        if (condition.HasValue)
        {
            query = query.Where(b => b.Condition == condition.Value);
        }

        // Exchange type filter
        if (exchangeType.HasValue)
        {
            query = query.Where(b => b.ExchangeType == exchangeType.Value);
        }

        // Price range
        if (minPrice.HasValue)
        {
            query = query.Where(b => b.Price >= minPrice.Value);
        }

        if (maxPrice.HasValue)
        {
            query = query.Where(b => b.Price <= maxPrice.Value);
        }

        // Sorting (Exclusive active auctions always appear first on page 1)
        query = sortBy?.ToLower() switch
        {
            "price_asc" => query.OrderByDescending(b => b.IsExclusive && !b.AuctionFinalized).ThenBy(b => b.CurrentHighestBid ?? b.Price).ThenByDescending(b => b.CreatedAt),
            "price_desc" => query.OrderByDescending(b => b.IsExclusive && !b.AuctionFinalized).ThenByDescending(b => b.CurrentHighestBid ?? b.Price).ThenByDescending(b => b.CreatedAt),
            "title" => query.OrderByDescending(b => b.IsExclusive && !b.AuctionFinalized).ThenBy(b => b.Title),
            _ => query.OrderByDescending(b => b.IsExclusive && !b.AuctionFinalized).ThenByDescending(b => b.CreatedAt)
        };

        var totalCount = await query.CountAsync();

        var items = await query
            .Skip((pageIndex - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return (items, totalCount);
    }

    public async Task<int> CountActiveListingsByUserAsync(int userId)
    {
        return await _dbContext.Books
            .CountAsync(b => b.OwnerId == userId && b.Status == BookStatus.Available);
    }

    public async Task<int> CountReservedListingsByUserAsync(int userId)
    {
        return await _dbContext.Books
            .CountAsync(b => b.OwnerId == userId && b.Status == BookStatus.Reserved);
    }

    public async Task<IEnumerable<Book>> GetActiveExclusiveBooksAsync(int take = 6)
    {
        var now = DateTime.UtcNow;
        return await _dbContext.Books
            .Include(b => b.Category)
            .Include(b => b.Department)
            .Include(b => b.Owner)
            .Include(b => b.HighestBidder)
            .Include(b => b.Bids)
            .Where(b => b.IsExclusive &&
                        !b.AuctionFinalized &&
                        b.Status == BookStatus.Available &&
                        b.AuctionEndsAt.HasValue &&
                        b.AuctionEndsAt.Value > now)
            .OrderBy(b => b.AuctionEndsAt)
            .ThenByDescending(b => b.CreatedAt)
            .Take(take)
            .ToListAsync();
    }

    public async Task<BookBid> AddBidAsync(BookBid bid)
    {
        await _dbContext.BookBids.AddAsync(bid);
        await _dbContext.SaveChangesAsync();
        return bid;
    }

    public async Task<int> FinalizeExpiredAuctionsAsync()
    {
        var now = DateTime.UtcNow;
        var expiredBooks = await _dbContext.Books
            .Include(b => b.HighestBidder)
            .Include(b => b.Owner)
            .Where(b => b.IsExclusive &&
                        !b.AuctionFinalized &&
                        b.Status == BookStatus.Available &&
                        b.AuctionEndsAt.HasValue &&
                        b.AuctionEndsAt.Value <= now)
            .ToListAsync();

        if (expiredBooks.Count == 0)
        {
            return 0;
        }

        foreach (var book in expiredBooks)
        {
            book.AuctionFinalized = true;
            book.UpdatedAt = now;

            if (book.HighestBidderId.HasValue && book.CurrentHighestBid.HasValue)
            {
                // Award book to highest bidder and create an accepted BookRequest + Conversation for handover
                book.Status = BookStatus.Reserved;
                book.Price = book.CurrentHighestBid.Value;

                var winningRequest = new BookRequest
                {
                    BookId = book.BookId,
                    RequesterId = book.HighestBidderId.Value,
                    Status = RequestStatus.Accepted,
                    RequestMessage = $"Won Exclusive Book Auction with highest bid of ৳{book.CurrentHighestBid.Value:N0}.",
                    CreatedAt = now,
                    UpdatedAt = now,
                    Conversation = new Conversation
                    {
                        CreatedAt = now
                    }
                };

                await _dbContext.BookRequests.AddAsync(winningRequest);
                await _dbContext.SaveChangesAsync();

                // Notify winner
                await _dbContext.Notifications.AddAsync(new Notification
                {
                    UserId = book.HighestBidderId.Value,
                    Title = "You Won the Exclusive Auction!",
                    Message = $"Congratulations! You won \"{book.Title}\" with your highest bid of ৳{book.CurrentHighestBid.Value:N0}. Coordinate handover with the owner now.",
                    Type = NotificationType.RequestAccepted,
                    RelatedEntityType = "BookRequest",
                    RelatedEntityId = winningRequest.RequestId,
                    NavigationUrl = $"/requests/details/{winningRequest.RequestId}",
                    CreatedAt = now
                });

                // Notify owner
                await _dbContext.Notifications.AddAsync(new Notification
                {
                    UserId = book.OwnerId,
                    Title = "Exclusive Auction Ended — Winner Selected",
                    Message = $"Your exclusive auction for \"{book.Title}\" ended! Highest bidder {book.HighestBidder?.FullName ?? "Student"} won at ৳{book.CurrentHighestBid.Value:N0}.",
                    Type = NotificationType.RequestReceived,
                    RelatedEntityType = "BookRequest",
                    RelatedEntityId = winningRequest.RequestId,
                    NavigationUrl = $"/requests/details/{winningRequest.RequestId}",
                    CreatedAt = now
                });
            }
            else
            {
                // No bids placed before deadline
                book.Status = BookStatus.Inactive;
                await _dbContext.Notifications.AddAsync(new Notification
                {
                    UserId = book.OwnerId,
                    Title = "Exclusive Auction Expired (No Bids)",
                    Message = $"Your exclusive auction for \"{book.Title}\" ended without any bids and has been marked inactive.",
                    Type = NotificationType.BookUnavailable,
                    RelatedEntityType = "Book",
                    RelatedEntityId = book.BookId,
                    NavigationUrl = $"/books/details/{book.BookId}",
                    CreatedAt = now
                });
            }
        }

        await _dbContext.SaveChangesAsync();
        return expiredBooks.Count;
    }
}

