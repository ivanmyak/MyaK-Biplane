---
name: modern-csharp-myak
description: >
  Современный C# 14 / .NET 10 в стиле MyaK Biplane: primary constructors, collection
  expressions, record и record struct, pattern matching, Span<T>, raw string literals,
  required. Использовать при написании и обновлении C#-кода. Не использовать возможности
  C# 15 / net11.0 — решение собирается под net10.0.
---

# Современный C# (C# 14 / .NET 10)

## Контекст проекта

- Все проекты решения (`MyaKBiplane.Core`, `.Shared`, `.Game`, `.Server`, `.Client`,
  `.Tests`) собираются под `net10.0`; `LangVersion=latest` в `Directory.Build.props`.
  Значит, доступен **C# 14**, но не C# 15.
- `MyaKBiplane.Core` — детерминированная симуляция матча. Не добавлять в неё
  недетерминированные источники (случайность, текущее время, состояние UI).
- Комментарии и XML-доки писать **на русском**, в стиле существующего кода;
  правила оформления — в скилле `csharp-docs-myak`.

## Принципы

1. Использовать стабильные возможности языка, а не обходные библиотечные приёмы.
2. Читаемость важнее хитрости: pattern matching и expression-bodied члены — там,
   где они упрощают код; глубоко вложенные паттерны — плохо.
3. Значимые типы там, где это выгодно: `record struct`, `Span<T>`, стековое
   выделение для уменьшения давления на GC.
4. Неизменяемость по умолчанию: `record`, `readonly`, `init`, `required`, чтобы
   некорректное состояние было невозможно выразить.

## Шпаргалка по возможностям C# 14

| Возможность | Применение | Пример |
| --- | --- | --- |
| Primary constructors | DI и устранение полей-присваиваний | `public class OrderService(IOrderRepo repo, TimeProvider clock) { }` |
| Collection expressions | `[]` для коллекций + spread | `List<string> names = ["Alice", "Bob"];` / `int[] all = [..a, ..b, 99];` |
| Records | DTO, контракты, неизменяемые данные | `public record CreateOrderRequest(string CustomerId, List<OrderItem> Items);` |
| `readonly record struct` | Малые значимые типы | `public readonly record struct Money(decimal Amount, string Currency);` |
| Pattern matching | `switch`-выражения, property-паттерны | `order switch { { Total: > 1000 } => "Premium", _ => "Standard" };` |
| List patterns | Разбор массивов и списков | `items switch { [] => "Empty", [var x] => $"One: {x}", [var f, .., var l] => $"{f}..{l}" };` |
| `Span<T>` | Срезы без аллокаций | `ReadOnlySpan<char> trimmed = input.Trim(); int.TryParse(trimmed[4..], out var id);` |
| Raw string literals | Многострочные SQL, JSON, XML | `var sql = """ SELECT ... """;` |
| `required` | Обязательная инициализация | `public required string ConnectionString { get; init; }` |
| Ключевое слово `field` | Валидация в автосвойстве без ручного поля | `set => field = value?.Trim() ?? throw new ArgumentNullException(nameof(value));` |
| Extension members | Свойства и статические члены-расширения | `extension(Order order) { public decimal TotalWithTax => order.Total * 1.2m; }` |

### Ключевое слово `field` (C# 14)

Позволяет обращаться к сгенерированному полю автосвойства, не объявляя его вручную:

```csharp
public sealed class Product
{
    public string Name
    {
        get => field;
        set => field = value?.Trim() ?? throw new ArgumentNullException(nameof(value));
    }

    public decimal Price
    {
        get => field;
        set => field = value >= 0 ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }
}
```

Ленивая инициализация без `Lazy<T>` и ручного поля:

```csharp
public IReadOnlyList<Product> Products
{
    get => field ??= LoadProducts();
}
```

### Extension members (C# 14)

Блоки `extension` внутри статического класса дают свойства и статические члены-расширения:

```csharp
public static class OrderExtensions
{
    extension(Order order)
    {
        public decimal TotalWithTax => order.Total * 1.2m;
        public bool IsHighValue => order.Total > 1000m;
    }

    extension(Order)
    {
        public static Order Empty => Order.Create("none", [], DateTimeOffset.MinValue);
    }
}
```

Классические методы расширения с `this` продолжают работать; блоки `extension`
использовать, когда нужны свойства или несколько членов для одного получателя.

## Anti-patterns

```csharp
// ПЛОХО — ручное поле там, где работает field
private string _name;
public string Name { get => _name; set => _name = value ?? throw new ArgumentNullException(); }

// ПЛОХО — старая инициализация коллекции
var list = new List<int>() { 1, 2, 3 };

// ПЛОХО — кортеж вместо record для доменного типа
(string Name, decimal Price) product = ("Widget", 9.99m);
// ХОРОШО
public record Product(string Name, decimal Price);

// ПЛОХО — слишком глубокий паттерн
if (order is { Customer: { Address: { Country: { Code: "US" } } } })
// ХОРОШО
if (order.Customer.Address.Country.Code == "US")

// ПЛОХО — var, когда тип неочевиден
var result = Process(order);
// ХОРОШО
Result<Order> result = Process(order);
```

## Что брать не стоит

Из оригинального скилла **исключены** возможности C# 15 / `net11.0` — они не
скомпилируются в нашем решении:

- `union` и `closed` иерархии;
- extension indexers;
- аргументы в collection expressions (`[with(...), ...]`);
- именованные `break` / `continue`.

Также выброшены ссылки на скиллы, которых в проекте нет (`dependency-injection`,
`error-handling`, `de-sloppify`).

## Выбор конструкции

| Ситуация | Рекомендация |
| --- | --- |
| DTO / сетевой контракт | `record` (ссылочный тип) |
| Малый значимый тип (2–3 поля) | `readonly record struct` |
| Сервис с DI | primary constructor |
| Создание коллекции | collection expression `[]` |
| Свойство с валидацией | ключевое слово `field` |
| Многострочная строка | raw string literal `"""` |
| Срезы строк/массивов | `Span<T>` |
| Проверка типа + извлечение | pattern matching (`is` / `switch`) |
| Обязательная инициализация | `required` |
| Методы для внешнего типа | extension members |

---

Адаптировано из <https://www.skills.sh/codewithmukesh/dotnet-agent-kit/modern-csharp>
(источник: `codewithmukesh/dotnet-agent-kit`).
