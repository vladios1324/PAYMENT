using System.Net.Http.Json;
using PaymentModule.Client.Models;

namespace PaymentModule.Client.Contexts;

public static class AuthContext
{
    public static async Task<AuthModel> LoginAsync(string login, string password)
    {
        var response = await ApiContext.Client.PostAsJsonAsync("api/auth/login", new { login, password });
        if (!response.IsSuccessStatusCode)
            throw new Exception(await ApiContext.ReadErrorAsync(response));

        var auth = await response.Content.ReadFromJsonAsync<AuthModel>(ApiContext.JsonOptions)
                   ?? throw new Exception("Пустой ответ от сервера.");

        ApiContext.CurrentUser = auth;
        ApiContext.SetToken(auth.Token);
        return auth;
    }

    public static void Logout()
    {
        ApiContext.CurrentUser = null;
        ApiContext.SetToken(null);
    }
}
