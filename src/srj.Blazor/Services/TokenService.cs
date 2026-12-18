
using Microsoft.JSInterop;
using System.Globalization;

namespace srj.Blazor.Services;

public class TokenService
{
    private readonly IJSRuntime _js;

    private DateTime _expiry;
    private string? _token;
    private string? _userName;

    private bool _initialized;
    private readonly SemaphoreSlim _initializationLock = new(1, 1);

    public TokenService(IJSRuntime js)
    {
        _js = js;
    }

    public async Task SetTokenAsync(
        string token,
        string userName,
        DateTime expiry)
    {
        _token = token;
        _userName = userName;
        _expiry = expiry.Kind == DateTimeKind.Utc
            ? expiry
            : expiry.ToUniversalTime();

        await _js.InvokeVoidAsync(
            "sessionStorage.setItem", "srj_token", _token);

        await _js.InvokeVoidAsync(
            "sessionStorage.setItem", "srj_username", _userName);

        await _js.InvokeVoidAsync(
            "sessionStorage.setItem",
            "srj_expiry",
            _expiry.ToString("O", CultureInfo.InvariantCulture));

        _initialized = true;
    }

    public async Task InitializeAsync()
    {
        if (_initialized)
            return;

        await _initializationLock.WaitAsync();

        try
        {
            if (_initialized)
                return;

            _token = await _js.InvokeAsync<string?>(
                "sessionStorage.getItem", "srj_token");

            _userName = await _js.InvokeAsync<string?>(
                "sessionStorage.getItem", "srj_username");

            var expiry = await _js.InvokeAsync<string?>(
                "sessionStorage.getItem", "srj_expiry");

            if (DateTime.TryParse(
                expiry,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsedExpiry))
            {
                _expiry = parsedExpiry.Kind == DateTimeKind.Utc
                    ? parsedExpiry
                    : parsedExpiry.ToUniversalTime();
            }
            else
            {
                _expiry = DateTime.MinValue;
            }

            _initialized = true;
        }
        finally
        {
            _initializationLock.Release();
        }
    }

    public async Task<string?> GetTokenAsync()
    {
        await InitializeAsync();
        return _token;
    }

    public async Task<string?> GetUserNameAsync()
    {
        await InitializeAsync();
        return _userName;
    }

    public async Task<DateTime> GetExpiryAsync()
    {
        await InitializeAsync();
        return _expiry;
    }

    public async Task<bool> IsExpiredAsync()
    {
        await InitializeAsync();

        return string.IsNullOrWhiteSpace(_token)
            || DateTime.UtcNow >= _expiry;
    }

    public async Task ClearAsync()
    {
        _token = null;
        _userName = null;
        _expiry = DateTime.MinValue;

        await _js.InvokeVoidAsync(
            "sessionStorage.removeItem", "srj_token");

        await _js.InvokeVoidAsync(
            "sessionStorage.removeItem", "srj_username");

        await _js.InvokeVoidAsync(
            "sessionStorage.removeItem", "srj_expiry");

        _initialized = true;
    }
}
