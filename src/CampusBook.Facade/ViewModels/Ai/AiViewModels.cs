using System.ComponentModel.DataAnnotations;
using CampusBook.Entities;

namespace CampusBook.Facade.ViewModels.Ai;

public class BookAssistantRequest
{
    [Required(ErrorMessage = "Please enter what kind of book you are looking for.")]
    [MaxLength(500, ErrorMessage = "Message cannot exceed 500 characters.")]
    public string Message { get; set; } = string.Empty;
}

public class AssistantBookItem
{
    public int BookId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public ExchangeType ExchangeType { get; set; }
    public BookCondition Condition { get; set; }
    public string CategoryName { get; set; } = string.Empty;
    public string? DepartmentName { get; set; }
    public string? ImageUrl { get; set; }
    public bool IsExclusive { get; set; }
}

public class BookAssistantResponse
{
    public string Reply { get; set; } = string.Empty;
    public bool UsedAi { get; set; }
    public List<AssistantBookItem> Books { get; set; } = new();
    public List<string> AppliedFilters { get; set; } = new();
    public string BrowseUrl { get; set; } = "/books";
}

public class ClassificationRequest
{
    [MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    [MaxLength(150)]
    public string? Author { get; set; }

    [MaxLength(2000)]
    public string? Description { get; set; }
}

public class ClassificationSuggestion
{
    public int? CategoryId { get; set; }
    public string? CategoryName { get; set; }
    public int? DepartmentId { get; set; }
    public string? DepartmentName { get; set; }
    public string Confidence { get; set; } = "low";
    public string Reason { get; set; } = string.Empty;
    public bool UsedAi { get; set; }
}

public class AdminAiInsightsViewModel
{
    public string Headline { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public List<string> TopPerformers { get; set; } = new();
    public List<string> FallingBehind { get; set; } = new();
    public List<string> UserSegments { get; set; } = new();
    public List<string> Recommendations { get; set; } = new();
    public List<string> Risks { get; set; } = new();
    public bool UsedAi { get; set; }
    public DateTime GeneratedAtUtc { get; set; } = DateTime.UtcNow;
}
