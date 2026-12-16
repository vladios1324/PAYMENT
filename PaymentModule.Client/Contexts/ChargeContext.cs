using System.Net.Http.Json;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Contexts;

public static class ChargeContext
{
    public static async Task<List<ChargeModel>> GetAllAsync()
    {
        var response = await ApiContext.Client.GetAsync("api/charges");
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
        return await response.Content.ReadFromJsonAsync<List<ChargeModel>>(ApiContext.JsonOptions) ?? new();
    }

    public static async Task<List<ChargeModel>> GetByResidentAsync(uint residentId)
    {
        var response = await ApiContext.Client.GetAsync($"api/charges/resident/{residentId}");
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
        return await response.Content.ReadFromJsonAsync<List<ChargeModel>>(ApiContext.JsonOptions) ?? new();
    }

    public static async Task CreateAsync(uint residentId, uint tariffId, string periodStart, string periodEnd, string dueDate)
    {
        var response = await ApiContext.Client.PostAsJsonAsync("api/charges", new
        {
            residentId,
            tariffId,
            periodStart,
            periodEnd,
            dueDate,
            createdByUserId = ApiContext.CurrentUser?.IdUser
        });
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
    }

    public static async Task<BulkChargeResultModel> BulkCreateAsync(int year, int month, string dueDate)
    {
        var response = await ApiContext.Client.PostAsJsonAsync("api/charges/bulk", new
        {
            year,
            month,
            dueDate,
            createdByUserId = ApiContext.CurrentUser?.IdUser
        });
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
        return (await response.Content.ReadFromJsonAsync<BulkChargeResultModel>(ApiContext.JsonOptions))!;
    }

    public static async Task<byte[]> DownloadReceiptPdfAsync(ulong chargeId)
    {
        var response = await ApiContext.Client.GetAsync($"api/charges/{chargeId}/receipt-pdf");
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
        return await response.Content.ReadAsByteArrayAsync();
    }

    public static async Task DeleteAsync(ulong id)
    {
        var response = await ApiContext.Client.DeleteAsync($"api/charges/{id}");
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
    }
}