using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using srj.Application.Dtos.Request.Authentication;
using srj.Application.Dtos.Response.Authentication;
using srj.Blazor.Services.Interfaces;

namespace srj.Blazor.Services;

public class AuthenticationService : IAuthenticationService
{
    private readonly HttpClient _httpClient;

    public AuthenticationService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<LoginResponse> LoginAsync(LoginRequest request)
    {
        var response = await _httpClient.PostAsJsonAsync("auth/login", request);

        if (!response.IsSuccessStatusCode)
        {
            var apiError = await response.Content.ReadFromJsonAsync<ApiError>();

            throw new HttpRequestException(
                apiError?.Message ?? "Login failed.",
                null,
                response.StatusCode
            );
        }

        return await response.Content.ReadFromJsonAsync<LoginResponse>()
            ?? throw new InvalidOperationException("Invalid login response.");
    }

    public async Task RegisterAsync(RegisterRequest request)
    {
        var response = await _httpClient.PostAsJsonAsync("auth/register", request);

        if (!response.IsSuccessStatusCode)
        {
            var apiError = await response.Content.ReadFromJsonAsync<ApiError>();

            throw new HttpRequestException(
                apiError?.Message ?? "Registration failed.",
                null,
                response.StatusCode
            );
        }
    }

    private class ApiError
    {
        public string? Message { get; set; }
    }
}