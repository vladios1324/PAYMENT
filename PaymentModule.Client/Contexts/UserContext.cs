using System.Net.Http.Json;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Contexts;

public static class UserContext
{
    public static async Task<List<UserModel>> GetAllAsync()
    {
        var response = await ApiContext.Client.GetAsync("api/users");
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
        return await response.Content.ReadFromJsonAsync<List<UserModel>>(ApiContext.JsonOptions) ?? new();
    }

    public static async Task UpdateAsync(string idUser, uint roleId, uint? residentId, bool isActive)
    {
        var response = await ApiContext.Client.PutAsJsonAsync($"api/users/{Uri.EscapeDataString(idUser)}", new
        {
            idUser,
            roleId,
            residentId,
            isActive
        });
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
    }

    public static async Task<SyncResultModel> SyncAsync()
    {
        var response = await ApiContext.Client.PostAsync("api/users/sync", null);
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));
        return await response.Content.ReadFromJsonAsync<SyncResultModel>(ApiContext.JsonOptions) ?? new SyncResultModel();
    }
}
