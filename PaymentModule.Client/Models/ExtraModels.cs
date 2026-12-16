namespace PaymentModule.Client.Models;

public class BulkChargeResultModel
{
    public int Created { get; set; }
    public int Skipped { get; set; }
    public decimal TotalAmount { get; set; }
    public string PeriodStart { get; set; } = string.Empty;
    public string PeriodEnd { get; set; } = string.Empty;
}

public class DashboardSummaryModel
{
    public decimal MonthCharged { get; set; }
    public decimal MonthPaid { get; set; }
    public decimal TotalDebt { get; set; }
    public int UnverifiedCount { get; set; }
    public int ActiveResidentsCount { get; set; }
    public int DebtorsCount { get; set; }
}

public class ReceiptUploadResultModel
{
    public string ReceiptUrl { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
}

public class AiTextResponseModel
{
    public string Text { get; set; } = string.Empty;
}