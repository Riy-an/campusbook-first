using CampusBook.DataAccess;
using CampusBook.DataAccess.Implementation;
using CampusBook.Entities;
using CampusBook.Facade.Implementation;
using CampusBook.Facade.Services;
using CampusBook.Facade.ViewModels.Books;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace CampusBook.Tests;

public class ExclusiveAuctionTests
{
    private static (BookFacade facade, ApplicationDbContext context) CreateFacade(string dbName)
    {
        var context = TestDbContextFactory.Create(dbName);
        var bookRepo = new BookRepository(context);
        var reqRepo = new BookRequestRepository(context);
        var lookupRepo = new LookupRepository(context);
        var fileStorage = new Mock<IFileStorageService>().Object;
        var wantedRepo = new WantedBookRepository(context);
        var notifRepo = new NotificationRepository(context);
        var facade = new BookFacade(bookRepo, reqRepo, lookupRepo, fileStorage, wantedRepo, notifRepo, NullLogger<BookFacade>.Instance);
        return (facade, context);
    }

    [Fact]
    public async Task ExclusiveAuction_CreateBidAndAutoAwardHighestBidder_WorksEndToEnd()
    {
        var (facade, context) = CreateFacade(nameof(ExclusiveAuction_CreateBidAndAutoAwardHighestBidder_WorksEndToEnd));

        var owner = new User { UserId = 10, FullName = "Owner Student", StudentId = "S10", Email = "owner@univ.edu", PasswordHash = "h", RoleId = 1, IsActive = true };
        var bidder1 = new User { UserId = 11, FullName = "Bidder One", StudentId = "S11", Email = "b1@univ.edu", PasswordHash = "h", RoleId = 1, IsActive = true };
        var bidder2 = new User { UserId = 12, FullName = "Bidder Two", StudentId = "S12", Email = "b2@univ.edu", PasswordHash = "h", RoleId = 1, IsActive = true };
        context.Users.AddRange(owner, bidder1, bidder2);
        await context.SaveChangesAsync();

        // 1. Create Exclusive Book with base price 500 and duration 12 hours
        var createRes = await facade.CreateBookAsync(10, new BookCreateViewModel
        {
            Title = "Rare Signed Algorithms Edition",
            Author = "CLRS",
            CategoryId = 1,
            Condition = BookCondition.New,
            ExchangeType = ExchangeType.ExclusiveAuction,
            Price = 500,
            AuctionDurationHours = 12,
            Description = "Limited edition hardcover in mint condition."
        });

        Assert.True(createRes.Success);
        var bookId = createRes.Data;

        // 2. Appears in active exclusive top list
        var exclusiveTop = await facade.GetActiveExclusiveBooksAsync();
        Assert.Single(exclusiveTop);
        Assert.Equal(bookId, exclusiveTop[0].BookId);
        Assert.True(exclusiveTop[0].IsExclusive);

        // 3. Owner cannot bid on own book
        var ownerBid = await facade.PlaceBidAsync(bookId, 10, 600);
        Assert.False(ownerBid.Success);

        // 4. Bid below base price rejected
        var lowBid = await facade.PlaceBidAsync(bookId, 11, 450);
        Assert.False(lowBid.Success);

        // 5. Bidder 1 places valid bid at base price (500)
        var bid1 = await facade.PlaceBidAsync(bookId, 11, 500);
        Assert.True(bid1.Success);

        // 6. Equal bid by Bidder 2 rejected (must be strictly higher)
        var tieBid = await facade.PlaceBidAsync(bookId, 12, 500);
        Assert.False(tieBid.Success);

        // 7. Bidder 2 outbids with 650 -> Bidder 1 receives outbid notification
        var bid2 = await facade.PlaceBidAsync(bookId, 12, 650);
        Assert.True(bid2.Success);

        var outbidNotif = await context.Notifications.FirstOrDefaultAsync(n => n.UserId == 11 && n.Title.Contains("Outbid"));
        Assert.NotNull(outbidNotif);

        // 8. Simulate auction expiration -> auto-finalizes and awards to Bidder 2
        var bookEntity = await context.Books.FindAsync(bookId);
        bookEntity!.AuctionEndsAt = DateTime.UtcNow.AddMinutes(-1);
        await context.SaveChangesAsync();

        var detailsAfterEnd = await facade.GetBookDetailsAsync(bookId, 12);
        Assert.NotNull(detailsAfterEnd);
        Assert.True(detailsAfterEnd.AuctionFinalized);
        Assert.Equal(BookStatus.Reserved, detailsAfterEnd.Status);
        Assert.Equal(12, detailsAfterEnd.HighestBidderId);
        Assert.Equal(650, detailsAfterEnd.CurrentHighestBid);

        // Accepted BookRequest + Conversation created automatically for winner (Bidder 2)
        var winningReq = await context.BookRequests.Include(r => r.Conversation).FirstOrDefaultAsync(r => r.BookId == bookId);
        Assert.NotNull(winningReq);
        Assert.Equal(12, winningReq.RequesterId);
        Assert.Equal(RequestStatus.Accepted, winningReq.Status);
        Assert.NotNull(winningReq.Conversation);
    }
}
