using System.Net.Http.Json;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Contexts;

public static class ResidentContext
{
    public static async Task<List<ResidentModel>> GetAllAsync()
    {
        var response = await ApiContext.Client.GetAsync("api/residents");
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
        return await response.Content.ReadFromJsonAsync<List<ResidentModel>>(ApiContext.JsonOptions) ?? new();
    }

    public static async Task<SyncResultModel> SyncAsync()
    {
        var response = await ApiContext.Client.PostAsync("api/residents/sync", null);
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
        return await response.Content.ReadFromJsonAsync<SyncResultModel>(ApiContext.JsonOptions) ?? new SyncResultModel();
    }

    public static async Task<List<BalanceModel>> GetDebtorsAsync()
    {
        var response = await ApiContext.Client.GetAsync("api/residents/debtors");
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
        return await response.Content.ReadFromJsonAsync<List<BalanceModel>>(ApiContext.JsonOptions) ?? new();
    }

    public static async Task<BalanceModel> GetBalanceAsync(uint residentId)
    {
        var response = await ApiContext.Client.GetAsync($"api/residents/{residentId}/balance");
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
        return (await response.Content.ReadFromJsonAsync<BalanceModel>(ApiContext.JsonOptions))!;
    }

    public static async Task UpdateAsync(uint id, uint tariffId, string? benefitDoc)
    {
        var response = await ApiContext.Client.PutAsJsonAsync($"api/residents/{id}", new { tariffId, benefitDoc });
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
    }
}