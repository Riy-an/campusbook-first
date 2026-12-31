namespace CampusBook.DataAccess.Interface;

public class CategoryInsightMetric
{
    public string Name { get; set; } = string.Empty;
    public int TotalListings { get; set; }
    public int AvailableListings { get; set; }
    public int SoldCount { get; set; }
    public int ExchangedCount { get; set; }
    public decimal AverageSalePrice { get; set; }
    public int StaleListings { get; set; }
}

public class DepartmentSellerMetric
{
    public string DepartmentName { get; set; } = string.Empty;
    public int ActiveSellers { get; set; }
    public int CompletedTransactions { get; set; }
}

public class ExchangeTypeInsightMetric
{
    public string ExchangeType { get; set; } = string.Empty;
    public int TotalListings { get; set; }
    public int CompletedCount { get; set; }
}

public class TopRequestedBookMetric
{
    public string Title { get; set; } = string.Empty;
    public int RequestCount { get; set; }
}

public class AiInsightAggregates
{
    public List<CategoryInsightMetric> CategoryMetrics { get; set; } = new();
    public List<DepartmentSellerMetric> DepartmentSellerMetrics { get; set; } = new();
    public List<ExchangeTypeInsightMetric> ExchangeTypeMetrics { get; set; } = new();
    public List<TopRequestedBookMetric> TopRequestedBooks { get; set; } = new();
}
