using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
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

    public static async Task<PaymentModel> SubmitReceiptAsync(uint? residentId, string localFilePath)
    {
        using var form = new MultipartFormDataContent();
        if (residentId.HasValue)
            form.Add(new StringContent(residentId.Value.ToString()), "residentId");

        await using var fs = File.OpenRead(localFilePath);
        using var streamContent = new StreamContent(fs);
        streamContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(streamContent, "file", Path.GetFileName(localFilePath));

        var response = await ApiContext.Client.PostAsync("api/payments/submit-receipt", form);
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));

        return (await response.Content.ReadFromJsonAsync<PaymentModel>(ApiContext.JsonOptions))!;
    }

    public static async Task<(byte[] Bytes, string FileName)> DownloadReceiptFileAsync(string receiptUrl)
    {
        var relative = receiptUrl.TrimStart('/');
        var response = await ApiContext.Client.GetAsync(relative);
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));

        var bytes = await response.Content.ReadAsByteArrayAsync();
        var fileName = Path.GetFileName(relative);
        if (string.IsNullOrWhiteSpace(fileName))
            fileName = "receipt.pdf";

        return (bytes, fileName);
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