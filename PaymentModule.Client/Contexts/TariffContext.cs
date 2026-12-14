using System.Net.Http.Json;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Contexts;

public static class TariffContext
{
    public static async Task<List<TariffModel>> GetAllAsync()
    {
        var response = await ApiContext.Client.GetAsync("api/tariffs");
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
        return await response.Content.ReadFromJsonAsync<List<TariffModel>>(ApiContext.JsonOptions) ?? new();
    }

    public static async Task CreateAsync(string residentType, string categoryName, string billingUnit, decimal rentAmount, decimal utilitiesAmount, string? note)
    {
        var response = await ApiContext.Client.PostAsJsonAsync("api/tariffs", new
        {
            residentType,
            categoryName,
            billingUnit,
            rentAmount,
            utilitiesAmount,
            validFrom = DateTime.Today.ToString("yyyy-MM-dd"),
            note
        });
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
    }

    public static async Task DeleteAsync(uint id)
    {
        var response = await ApiContext.Client.DeleteAsync($"api/tariffs/{id}");
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
    }
}
