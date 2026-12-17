using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Contexts;

public class RecognizedReceiptModel
{
    public decimal Amount { get; set; }
    public string? ServiceRecipient { get; set; }
    public string? PaymentPurpose { get; set; }
    public string? ReceiptNumber { get; set; }
    public string ReceiptUrl { get; set; } = string.Empty;
}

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

    public static async Task<RecognizedReceiptModel> RecognizeReceiptAsync(string localFilePath, ulong? excludePaymentId = null)
    {
        using var form = new MultipartFormDataContent();
        if (excludePaymentId.HasValue)
            form.Add(new StringContent(excludePaymentId.Value.ToString()), "excludePaymentId");

        await using var fs = File.OpenRead(localFilePath);
        using var streamContent = new StreamContent(fs);
        streamContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(streamContent, "file", Path.GetFileName(localFilePath));

        var response = await ApiContext.Client.PostAsync("api/payments/recognize-receipt", form);
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));

        return (await response.Content.ReadFromJsonAsync<RecognizedReceiptModel>(ApiContext.JsonOptions))!;
    }

    public static async Task<PaymentModel> ConfirmReceiptAsync(uint? residentId, RecognizedReceiptModel recognized)
    {
        var response = await ApiContext.Client.PostAsJsonAsync("api/payments/confirm-receipt", new
        {
            residentId,
            amount = recognized.Amount,
            serviceRecipient = recognized.ServiceRecipient,
            paymentPurpose = recognized.PaymentPurpose,
            receiptNumber = recognized.ReceiptNumber,
            receiptUrl = recognized.ReceiptUrl
        });

        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));

        return (await response.Content.ReadFromJsonAsync<PaymentModel>(ApiContext.JsonOptions))!;
    }

    public static async Task<PaymentModel> UpdateReceiptAsync(ulong paymentId, uint? residentId, RecognizedReceiptModel recognized)
    {
        var response = await ApiContext.Client.PutAsJsonAsync($"api/payments/{paymentId}/receipt", new
        {
            residentId,
            amount = recognized.Amount,
            serviceRecipient = recognized.ServiceRecipient,
            paymentPurpose = recognized.PaymentPurpose,
            receiptNumber = recognized.ReceiptNumber,
            receiptUrl = recognized.ReceiptUrl
        });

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

        var cd = response.Content.Headers.ContentDisposition;
        var fileName = cd?.FileNameStar ?? cd?.FileName?.Trim('"');

        if (string.IsNullOrWhiteSpace(fileName))
        {
            var ext = response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant() switch
            {
                "application/pdf" => ".pdf",
                "image/png" => ".png",
                "image/webp" => ".webp",
                "image/jpeg" => ".jpg",
                _ => Path.GetExtension(relative)
            };

            if (string.IsNullOrWhiteSpace(ext))
                ext = ".pdf";

            fileName = $"receipt_{DateTime.Now:yyyyMMdd_HHmmss}{ext}";
        }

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