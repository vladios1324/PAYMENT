using System.Net.Http;
using System.Net.Http.Json;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Contexts;

public static class PaymentContext
{
    public static async Task<List<PaymentModel>> GetAllAsync()
    {
        var response = await ApiContext.Client.GetAsync("api/payments");
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
        return await response.Content.ReadFromJsonAsync<List<PaymentModel>>(ApiContext.JsonOptions) ?? new();
    }

    public static async Task<List<PaymentModel>> GetUnverifiedAsync()
    {
        var response = await ApiContext.Client.GetAsync("api/payments/unverified");
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
        return await response.Content.ReadFromJsonAsync<List<PaymentModel>>(ApiContext.JsonOptions) ?? new();
    }

    public static async Task<List<PaymentModel>> GetByResidentAsync(uint residentId)
    {
        var response = await ApiContext.Client.GetAsync($"api/payments/resident/{residentId}");
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
        return await response.Content.ReadFromJsonAsync<List<PaymentModel>>(ApiContext.JsonOptions) ?? new();
    }

    public static async Task CreateAsync(uint residentId, ulong? chargeId, decimal amount, string recipient, string purpose, string receiptNumber, string receiptUrl)
    {
        var response = await ApiContext.Client.PostAsJsonAsync("api/payments", new
        {
            residentId,
            chargeId,
            amount,
            serviceRecipient = recipient,
            paymentPurpose = purpose,
            receiptNumber,
            receiptUrl
        });
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
    }

    public static async Task VerifyAsync(ulong paymentId, bool isVerified)
    {
        var request = new HttpRequestMessage(HttpMethod.Patch, $"api/payments/{paymentId}/verify")
        {
            Content = JsonContent.Create(new
            {
                isVerified,
                verifiedByUserId = ApiContext.CurrentUser?.IdUser
            })
        };
        var response = await ApiContext.Client.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
    }

    public static async Task DeleteAsync(ulong id)
    {
        var response = await ApiContext.Client.DeleteAsync($"api/payments/{id}");
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
    }
}
