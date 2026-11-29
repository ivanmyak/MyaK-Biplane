using System.Globalization;
using Microsoft.JSInterop;

namespace MyaKBiplane.Client.Services;

/// <summary>
/// Хранит выбранный язык интерфейса и применяет его к текущей культуре.
/// </summary>
public sealed class LanguageService(IJSRuntime js)
{
    private const string StorageKey = "myakLanguage";

    /// <summary>Код активного языка: <c>ru</c> или <c>en</c>.</summary>
    public string Code { get; private set; } = "ru";

    /// <summary>Вызывается после смены языка, чтобы обновить интерфейс.</summary>
    public event Action? LanguageChanged;

    /// <summary>Читает сохранённый язык и применяет его.</summary>
    public async Task InitializeAsync()
    {
        try
        {
            var saved = await js.InvokeAsync<string>("localStorage.getItem", StorageKey);
            Code = saved is "en" or "ru" ? saved : "ru";
        }
        catch (JSException)
        {
            Code = "ru";
        }

        Apply();
    }

    /// <summary>Меняет язык и сохраняет выбор в браузере.</summary>
    public async Task SetLanguageAsync(string code)
    {
        if (code is not ("en" or "ru") || code == Code)
        {
            return;
        }

        Code = code;

        try
        {
            await js.InvokeVoidAsync("localStorage.setItem", StorageKey, code);
        }
        catch (JSException)
        {
            // Язык останется активным до перезагрузки страницы.
        }

        Apply();
    }

    private void Apply()
    {
        var culture = CultureInfo.GetCultureInfo(Code);
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        LanguageChanged?.Invoke();
    }
}
