using MyaKBiplane.Client.Resources;

namespace MyaKBiplane.Client.Services;

/// <summary>
/// Возвращает строку интерфейса для активного языка.
/// </summary>
/// <remarks>
/// Словарь английских строк вшит в сборку: ResourceManager в Blazor WASM не подхватывает
/// спутничные сборки при смене языка без перезагрузки страницы.
/// </remarks>
public sealed class AppLocalizer(LanguageService language)
{
    /// <summary>Возвращает перевод или исходный ключ, если перевода нет.</summary>
    public string this[string key] =>
        language.Code == "en" && AppStringsData.English.TryGetValue(key, out var value)
            ? value
            : key;
}
