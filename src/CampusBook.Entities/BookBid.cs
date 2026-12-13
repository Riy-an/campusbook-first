namespace CampusBook.Entities;

public class BookBid
{
    public int BidId { get; set; }

    public int BookId { get; set; }
    public virtual Book Book { get; set; } = null!;

    public int BidderId { get; set; }
    public virtual User Bidder { get; set; } = null!;

    public decimal Amount { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
