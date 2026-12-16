using System.Net.Http.Json;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Contexts;

public static class ReportContext
{
    public static async Task<DashboardSummaryModel> GetDashboardAsync()
    {
        var response = await ApiContext.Client.GetAsync("api/reports/dashboard");
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
        return (await response.Content.ReadFromJsonAsync<DashboardSummaryModel>(ApiContext.JsonOptions))!;
    }

    public static async Task<byte[]> DownloadDebtorsReportAsync(string format = "xlsx")
    {
        var response = await ApiContext.Client.GetAsync($"api/reports/debtors?format={Uri.EscapeDataString(format)}");
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
        return await response.Content.ReadAsByteArrayAsync();
    }

    public static async Task<byte[]> DownloadMonthlySummaryAsync(int year, int month, string format = "xlsx")
    {
        var response = await ApiContext.Client.GetAsync($"api/reports/summary?year={year}&month={month}&format={Uri.EscapeDataString(format)}");
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
        return await response.Content.ReadAsByteArrayAsync();
    }
}