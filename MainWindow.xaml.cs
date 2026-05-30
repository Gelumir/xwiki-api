﻿using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Windows;

namespace XWikiApiTester;

/// <summary>
/// Главное окно приложения для ручного тестирования XWiki REST API.
/// </summary>
public partial class MainWindow : Window
{
    // Используется для отправки всех HTTP-запросов к XWiki.
    private readonly HttpClient _httpClient;

    // Публичный доступ к клиенту для дочерних окон.
    internal HttpClient ApiClient => _httpClient;

    // Хранит суффикс, который нужно срезать с ошибочно введённого базового URL.
    private const string XWikiSuffix = "/xwiki";

    // Хранит фиксированную ссылку на документацию XWiki REST API.
    private const string XWikiRestApiDocsBaseUrl = "https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI";

    // Хранит рабочий класс объекта по умолчанию для тестового сервера.
    private const string DefaultObjectClass = "XWiki.XWikiComments";

    // Хранит OpenAI-compatible base URL LM Studio по умолчанию.
    private const string DefaultLmStudioApiBaseUrl = "http://192.168.1.3:9091/v1";

    // Хранит стандартный относительный путь chat completions.
    private const string LmStudioChatCompletionsPath = "/chat/completions";

    /// <summary>
    /// Инициализирует главное окно, HTTP-клиент и значения по умолчанию.
    /// </summary>
    public MainWindow()
    {
        InitializeComponent();
        // Создаёт HTTP-клиент для всех REST-запросов приложения.
        _httpClient = new HttpClient();
        // Добавляет заголовок Accept для получения JSON-ответов.
        _httpClient.DefaultRequestHeaders.Accept.Add(
            new MediaTypeWithQualityHeaderValue("application/json"));

        // Подписывается на потерю фокуса для автоматической нормализации базового URL.
        TxtWikiUrl.LostFocus += (_, _) => NormalizeBaseUrlInput();
        // Подписывается на потерю фокуса для нормализации адреса LM Studio.
        TxtLmStudioUrl.LostFocus += (_, _) => NormalizeLmStudioEndpointInput();
        // Нормализует базовый URL сразу после запуска окна.
        NormalizeBaseUrlInput();
        // Нормализует адрес LM Studio сразу после запуска окна.
        NormalizeLmStudioEndpointInput();

        if (string.Equals(TxtObject.Text, "XWiki.TagClass", StringComparison.Ordinal))
            // Подменяет неподходящий дефолтный класс на реально существующий на тестовом сервере.
            TxtObject.Text = DefaultObjectClass;
    }

    // ── Helpers ────────────────────────────────────────────────────────────────

    // Возвращает нормализованный базовый URL из поля ввода.
    internal string BaseUrl   => NormalizeBaseUrl(TxtWikiUrl.Text);

    // Возвращает выбранный идентификатор вики.
    internal string Wiki      => TxtWiki.Text;

    // Возвращает текущее пространство документа.
    internal string Space     => TxtSpace.Text;

    // Возвращает текущее имя страницы.
    private string Page      => TxtPage.Text;

    // Возвращает текущее имя страницы для дочерних окон.
    internal string PageName => Page;

    // Возвращает текущее имя вложения.
    private string Attachment => TxtAttachment.Text;

    // Возвращает выбранный класс объекта.
    private string ObjectClass => TxtObject.Text;

    // Возвращает введённый идентификатор пользователя.
    private string UserId    => TxtUserId.Text;

    // Возвращает нормализованный OpenAI-compatible base URL LM Studio.
    internal string LmStudioApiBaseUrl => NormalizeLmStudioApiBaseUrl(TxtLmStudioUrl.Text);

    // Возвращает нормализованный endpoint LM Studio для chat completions.
    internal string LmStudioEndpoint => LmStudioApiBaseUrl + LmStudioChatCompletionsPath;

    // Возвращает идентификатор модели LM Studio из UI.
    internal string LmStudioModel => TxtLmStudioModel.Text.Trim();

    // Обновляет выбранную модель LM Studio из дочернего окна.
    internal void SetLmStudioModel(string? modelId)
    {
        TxtLmStudioModel.Text = modelId?.Trim() ?? string.Empty;
    }

    /// <summary>
    /// Нормализует базовый URL XWiki, убирая пробелы, хвостовой слэш и лишний суффикс xwiki.
    /// </summary>
    /// <param name="rawUrl">Исходный URL из поля ввода.</param>
    /// <returns>Нормализованный базовый URL.</returns>
    private static string NormalizeBaseUrl(string? rawUrl)
    {
        // Удаляет пробелы по краям и хвостовой слэш.
        var normalized = (rawUrl ?? string.Empty).Trim().TrimEnd('/');
        // Срезает завершающий /xwiki, если пользователь ввёл его вручную.
        return normalized.EndsWith(XWikiSuffix, StringComparison.OrdinalIgnoreCase)
            ? normalized[..^XWikiSuffix.Length]
            : normalized;
    }

    /// <summary>
    /// Применяет нормализацию к полю базового URL прямо в UI.
    /// </summary>
    private void NormalizeBaseUrlInput()
    {
        // Вычисляет нормализованное значение базового URL.
        var normalized = NormalizeBaseUrl(TxtWikiUrl.Text);
        if (!string.Equals(TxtWikiUrl.Text, normalized, StringComparison.Ordinal))
            // Обновляет текстовое поле только при фактическом изменении.
            TxtWikiUrl.Text = normalized;
    }

    /// <summary>
    /// Нормализует адрес LM Studio до OpenAI-compatible base URL /v1.
    /// </summary>
    /// <param name="rawUrl">Исходный адрес LM Studio из поля ввода.</param>
    /// <returns>Базовый URL OpenAI-compatible API.</returns>
    private static string NormalizeLmStudioApiBaseUrl(string? rawUrl)
    {
        // Возвращает адрес по умолчанию, если пользователь не указал значение.
        var normalized = string.IsNullOrWhiteSpace(rawUrl)
            ? DefaultLmStudioApiBaseUrl
            : rawUrl.Trim().TrimEnd('/');

        // Добавляет http://, если пользователь ввёл только хост и порт без схемы.
        if (!normalized.Contains("://", StringComparison.Ordinal))
            normalized = "http://" + normalized;

        // Преобразует полный endpoint chat completions обратно в base URL API.
        if (normalized.EndsWith("/v1/chat/completions", StringComparison.OrdinalIgnoreCase))
            return normalized[..^"/chat/completions".Length];

        // Преобразует другие известные OpenAI-compatible endpoints обратно в base URL API.
        if (normalized.EndsWith("/v1/responses", StringComparison.OrdinalIgnoreCase))
            return normalized[..^"/responses".Length];

        if (normalized.EndsWith("/v1/completions", StringComparison.OrdinalIgnoreCase))
            return normalized[..^"/completions".Length];

        if (normalized.EndsWith("/v1/embeddings", StringComparison.OrdinalIgnoreCase))
            return normalized[..^"/embeddings".Length];

        // Сохраняет уже готовый API base URL без изменений.
        if (normalized.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
            return normalized;

        // Для базового адреса LM Studio добавляет стандартный префикс OpenAI-compatible API.
        return normalized + "/v1";
    }

    /// <summary>
    /// Применяет нормализацию к полю адреса LM Studio прямо в UI.
    /// </summary>
    private void NormalizeLmStudioEndpointInput()
    {
        // Вычисляет нормализованный OpenAI-compatible base URL LM Studio.
        var normalized = NormalizeLmStudioApiBaseUrl(TxtLmStudioUrl.Text);
        if (!string.Equals(TxtLmStudioUrl.Text, normalized, StringComparison.Ordinal))
            // Обновляет текстовое поле только при фактическом изменении.
            TxtLmStudioUrl.Text = normalized;
    }

    /// <summary>
    /// Настраивает Basic Authentication для последующего запроса.
    /// </summary>
    internal void SetAuth()
    {
        // Формирует строку логина и пароля для Basic Auth.
        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{TxtUsername.Text}:{TxtPassword.Password}"));
        // Записывает заголовок Authorization в HTTP-клиент.
        _httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
    }

    /// <summary>
    /// Возвращает значение параметра по имени из произвольного набора параметров.
    /// </summary>
    /// <param name="parameters">Коллекция параметров запроса.</param>
    /// <param name="name">Имя искомого параметра.</param>
    /// <returns>Значение параметра или пустая строка.</returns>
    private static string GetParamValue(IEnumerable<RequestParam> parameters, string name) =>
        parameters.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))?.Value ?? string.Empty;

    /// <summary>
    /// Проверяет обязательные path-параметры перед отправкой запроса.
    /// </summary>
    /// <param name="urlTemplate">Шаблон URL запроса.</param>
    /// <param name="urlParams">Набор итоговых path-параметров.</param>
    /// <returns>True, если запрос можно отправлять.</returns>
    private async Task<bool> ValidateRequestAsync(string urlTemplate, IReadOnlyList<RequestParam> urlParams)
    {
        if (urlTemplate.Contains("{attachment}", StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrWhiteSpace(GetParamValue(urlParams, "attachment")))
        {
            MessageBox.Show("Укажите имя вложения перед отправкой запроса.", "Не хватает параметра", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        if (urlTemplate.Contains("{className}", StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrWhiteSpace(GetParamValue(urlParams, "className")))
        {
            MessageBox.Show("Укажите класс объекта перед отправкой запроса.", "Не хватает параметра", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        if (urlTemplate.Contains("{version}", StringComparison.OrdinalIgnoreCase)
            && string.IsNullOrWhiteSpace(GetParamValue(urlParams, "version")))
        {
            MessageBox.Show("Укажите номер версии документа перед отправкой запроса.", "Не хватает параметра", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        return true;
    }

    /// <summary>
    /// Создаёт стандартный набор параметров пагинации XWiki REST API.
    /// </summary>
    /// <param name="startDefault">Значение смещения по умолчанию.</param>
    /// <param name="numberDefault">Значение лимита по умолчанию.</param>
    /// <returns>Список параметров start и number.</returns>
    private static List<RequestParam> PaginationParams(string startDefault = "0", string numberDefault = "25") =>
    [
        new RequestParam { Name = "start",  Value = startDefault,  Description = "Смещение (offset)",          PossibleValues = ["0","10","25","50","100"] },
        new RequestParam { Name = "number", Value = numberDefault, Description = "Макс. результатов (-1 = все)", PossibleValues = ["-1","10","25","50","100","1000"] }
    ];

    /// <summary>
    /// Создаёт булевый параметр с вариантами true/false.
    /// </summary>
    /// <param name="name">Имя параметра.</param>
    /// <param name="description">Описание параметра.</param>
    /// <param name="def">Значение по умолчанию.</param>
    /// <returns>Список из одного параметра для удобного переиспользования.</returns>
    private static List<RequestParam> BoolParam(string name, string description, string def = "false") =>
    [
        new RequestParam { Name = name, Value = def, Description = description, PossibleValues = ["false","true"] }
    ];

    /// <summary>
    /// Собирает query string из непустых параметров.
    /// </summary>
    /// <param name="qp">Набор query-параметров.</param>
    /// <returns>Строка query string с ведущим вопросительным знаком или пустая строка.</returns>
    private static string QueryString(IEnumerable<RequestParam> qp)
    {
        // Накапливает итоговую строку query-параметров.
        var sb = new StringBuilder();
        foreach (var p in qp)
        {
            if (string.IsNullOrWhiteSpace(p.Value)) continue;
            if (sb.Length > 0) sb.Append('&');
            sb.Append(Uri.EscapeDataString(p.Name));
            sb.Append('=');
            sb.Append(Uri.EscapeDataString(p.Value));
        }
        return sb.Length > 0 ? "?" + sb : "";
    }

    /// <summary>
    /// Собирает полный URL запроса из базового адреса, шаблона пути и параметров.
    /// </summary>
    /// <param name="baseUrl">Базовый адрес сервера.</param>
    /// <param name="urlTemplate">Шаблон пути с placeholder-параметрами.</param>
    /// <param name="urlParams">Path-параметры запроса.</param>
    /// <param name="queryParams">Query-параметры запроса.</param>
    /// <returns>Полный URL с media=json.</returns>
    private static string BuildUrl(string baseUrl, string urlTemplate, IEnumerable<RequestParam> urlParams, IEnumerable<RequestParam> queryParams)
    {
        // Начинает построение URL с шаблона пути.
        var path = urlTemplate;
        foreach (var p in urlParams)
            // Подставляет каждый path-параметр в URL-шаблон.
            path = path.Replace($"{{{p.Name}}}", Uri.EscapeDataString(p.Value));

        // Формирует query string из параметров запроса.
        var queryStr = QueryString(queryParams);
        // Гарантированно добавляет media=json к каждому запросу.
        queryStr += string.IsNullOrEmpty(queryStr) ? "?media=json" : "&media=json";
        return baseUrl + path + queryStr;
    }

    /// <summary>
    /// Преобразует историю страницы в компактный JSON со списком версий.
    /// </summary>
    /// <param name="responseText">Исходный JSON-ответ history endpoint.</param>
    /// <returns>Нормализованный JSON со списком версий.</returns>
    private static string BuildDocumentVersionsResponse(string responseText)
    {
        // Парсит исходный JSON-ответ history endpoint.
        using var document = JsonDocument.Parse(responseText);
        if (!document.RootElement.TryGetProperty("historySummaries", out var historySummaries)
            || historySummaries.ValueKind != JsonValueKind.Array)
        {
            return responseText;
        }

        // Накапливает итоговый список версий документа.
        var versions = new List<object>();
        // Хранит идентификатор документа для итогового JSON.
        string? pageId = null;

        foreach (var item in historySummaries.EnumerateArray())
        {
            if (pageId is null && item.TryGetProperty("pageId", out var pageIdElement))
                pageId = pageIdElement.GetString();

            // Преобразует время изменения версии в ISO-дату UTC.
            var modifiedUtc = item.TryGetProperty("modified", out var modifiedElement)
                && modifiedElement.TryGetInt64(out var modifiedUnixTime)
                    ? DateTimeOffset.FromUnixTimeMilliseconds(modifiedUnixTime).UtcDateTime.ToString("O")
                    : null;

            // Добавляет в итоговый список данные по одной версии.
            versions.Add(new
            {
                version = item.TryGetProperty("version", out var versionElement) ? versionElement.GetString() : null,
                modifiedUtc,
                author = item.TryGetProperty("modifier", out var modifierElement) ? modifierElement.GetString() : null,
                authorName = item.TryGetProperty("modifierName", out var modifierNameElement) ? modifierNameElement.GetString() : null,
                comment = item.TryGetProperty("comment", out var commentElement) ? commentElement.GetString() : null
            });
        }

        return JsonSerializer.Serialize(new
        {
            pageId,
            totalVersions = versions.Count,
            versions
        }, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>
    /// Преобразует ответ по конкретной версии документа в компактный JSON.
    /// </summary>
    /// <param name="responseText">Исходный JSON-ответ версии документа.</param>
    /// <returns>Нормализованный JSON по одной версии документа.</returns>
    private static string BuildDocumentVersionResponse(string responseText)
    {
        // Парсит JSON конкретной версии документа.
        using var document = JsonDocument.Parse(responseText);
        // Сохраняет корневой элемент JSON-ответа.
        var root = document.RootElement;

        // Преобразует дату создания документа в ISO-формат UTC.
        var createdUtc = root.TryGetProperty("created", out var createdElement)
            && createdElement.TryGetInt64(out var createdUnixTime)
                ? DateTimeOffset.FromUnixTimeMilliseconds(createdUnixTime).UtcDateTime.ToString("O")
                : null;

        // Преобразует дату последнего изменения версии в ISO-формат UTC.
        var modifiedUtc = root.TryGetProperty("modified", out var modifiedElement)
            && modifiedElement.TryGetInt64(out var modifiedUnixTime)
                ? DateTimeOffset.FromUnixTimeMilliseconds(modifiedUnixTime).UtcDateTime.ToString("O")
                : null;

        return JsonSerializer.Serialize(new
        {
            pageId = root.TryGetProperty("id", out var idElement) ? idElement.GetString() : null,
            page = root.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null,
            title = root.TryGetProperty("title", out var titleElement) ? titleElement.GetString() : null,
            version = root.TryGetProperty("version", out var versionElement) ? versionElement.GetString() : null,
            createdUtc,
            creator = root.TryGetProperty("creator", out var creatorElement) ? creatorElement.GetString() : null,
            modifiedUtc,
            modifier = root.TryGetProperty("modifier", out var modifierElement) ? modifierElement.GetString() : null,
            comment = root.TryGetProperty("comment", out var commentElement) ? commentElement.GetString() : null,
            content = root.TryGetProperty("content", out var contentElement) ? contentElement.GetString() : null
        }, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>
    /// Нормализует идентификатор пользователя до имени страницы профиля в пространстве XWiki.
    /// </summary>
    /// <param name="userReference">Исходная ссылка или имя пользователя.</param>
    /// <returns>Имя страницы профиля пользователя.</returns>
    private static string NormalizeUserPageName(string? userReference)
    {
        // Удаляет пробелы вокруг входного значения.
        var value = (userReference ?? string.Empty).Trim();
        if (value.Contains(':', StringComparison.Ordinal))
            // Срезает префикс wiki:space, если пришла полная ссылка на документ.
            value = value[(value.LastIndexOf(':') + 1)..];

        // Срезает префикс XWiki. из полного имени пользователя.
        return value.StartsWith("XWiki.", StringComparison.OrdinalIgnoreCase)
            ? value["XWiki.".Length..]
            : value;
    }

    /// <summary>
    /// Проверяет, является ли страница из пространства XWiki пользовательским профилем.
    /// </summary>
    /// <param name="pageSummary">Элемент pageSummary из REST-ответа.</param>
    /// <returns>True, если страница похожа на профиль пользователя.</returns>
    private static bool IsUserProfilePage(JsonElement pageSummary)
    {
        if (!pageSummary.TryGetProperty("links", out var linksElement) || linksElement.ValueKind != JsonValueKind.Array)
            return false;

        foreach (var link in linksElement.EnumerateArray())
        {
            if (!link.TryGetProperty("rel", out var relElement) || !string.Equals(relElement.GetString(), "http://www.xwiki.org/rel/parent", StringComparison.Ordinal))
                continue;

            // Получает родительскую ссылку страницы для анализа её типа.
            var href = link.TryGetProperty("href", out var hrefElement) ? hrefElement.GetString() : string.Empty;
            if (href is null)
                continue;

            if (href.EndsWith("/pages/XWikiUsers", StringComparison.OrdinalIgnoreCase)
                || href.EndsWith("/pages/UserDirectory", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Нормализует список страниц пространства XWiki в список пользовательских профилей.
    /// </summary>
    /// <param name="responseText">Исходный JSON-ответ списка страниц.</param>
    /// <returns>Компактный JSON со списком пользователей.</returns>
    private static string BuildUsersListResponse(string responseText)
    {
        // Парсит JSON-ответ списка страниц пространства XWiki.
        using var document = JsonDocument.Parse(responseText);
        if (!document.RootElement.TryGetProperty("pageSummaries", out var pageSummaries)
            || pageSummaries.ValueKind != JsonValueKind.Array)
        {
            return responseText;
        }

        // Накапливает найденные профили пользователей.
        var users = new List<object>();
        foreach (var pageSummary in pageSummaries.EnumerateArray())
        {
            if (!IsUserProfilePage(pageSummary))
                continue;

            // Считывает полное имя документа профиля.
            var fullName = pageSummary.TryGetProperty("id", out var idElement) ? idElement.GetString() : null;
            // Считывает короткое имя страницы профиля.
            var pageName = pageSummary.TryGetProperty("name", out var nameElement) ? nameElement.GetString() : null;
            // Добавляет одного пользователя в итоговый список.
            users.Add(new
            {
                userId = fullName,
                pageName,
                displayName = pageSummary.TryGetProperty("title", out var titleElement) ? titleElement.GetString() : null
            });
        }

        return JsonSerializer.Serialize(new
        {
            totalUsers = users.Count,
            users
        }, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>
    /// Нормализует REST-ответ объекта XWiki.XWikiUsers в компактный JSON профиля.
    /// </summary>
    /// <param name="responseText">Исходный JSON объекта профиля пользователя.</param>
    /// <returns>Упрощённый JSON профиля пользователя.</returns>
    private static string BuildUserProfileResponse(string responseText)
    {
        // Парсит JSON-ответ по объекту профиля пользователя.
        using var document = JsonDocument.Parse(responseText);
        // Сохраняет корневой элемент ответа.
        var root = document.RootElement;
        return JsonSerializer.Serialize(new
        {
            pageId = root.TryGetProperty("pageId", out var pageIdElement) ? pageIdElement.GetString() : null,
            wiki = root.TryGetProperty("wiki", out var wikiElement) ? wikiElement.GetString() : null,
            space = root.TryGetProperty("space", out var spaceElement) ? spaceElement.GetString() : null,
            userPage = root.TryGetProperty("pageName", out var pageNameElement) ? pageNameElement.GetString() : null,
            className = root.TryGetProperty("className", out var classElement) ? classElement.GetString() : null,
            properties = root.TryGetProperty("properties", out var propertiesElement) ? propertiesElement : default
        }, new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>
    /// Создаёт набор path-параметров только с идентификатором вики.
    /// </summary>
    private List<RequestParam> WikiParams() =>
    [
        new RequestParam { Name = "wiki", Value = Wiki, Description = "Идентификатор вики" }
    ];

    /// <summary>
    /// Создаёт набор path-параметров для вики и пространства.
    /// </summary>
    private List<RequestParam> WikiSpaceParams() =>
    [
        new RequestParam { Name = "wiki",  Value = Wiki,  Description = "Идентификатор вики" },
        new RequestParam { Name = "space", Value = Space, Description = "Имя пространства" }
    ];

    /// <summary>
    /// Создаёт набор path-параметров для вики, пространства и страницы.
    /// </summary>
    private List<RequestParam> WikiSpacePageParams() =>
    [
        new RequestParam { Name = "wiki",  Value = Wiki,  Description = "Идентификатор вики" },
        new RequestParam { Name = "space", Value = Space, Description = "Имя пространства" },
        new RequestParam { Name = "page",  Value = Page,  Description = "Имя страницы" }
    ];

    /// <summary>
    /// Создаёт набор path-параметров для запроса конкретной версии страницы.
    /// </summary>
    /// <param name="version">Номер версии документа.</param>
    private List<RequestParam> WikiSpacePageVersionParams(string version = "") =>
    [
        new RequestParam { Name = "wiki", Value = Wiki, Description = "Идентификатор вики" },
        new RequestParam { Name = "space", Value = Space, Description = "Имя пространства" },
        new RequestParam { Name = "page", Value = Page, Description = "Имя страницы" },
        new RequestParam { Name = "version", Value = version, Description = "Номер версии документа, например 3.1" }
    ];

    /// <summary>
    /// Создаёт набор path-параметров для работы с объектом указанного класса на странице.
    /// </summary>
    private List<RequestParam> WikiSpacePageClassParams() =>
    [
        new RequestParam { Name = "wiki",      Value = Wiki,        Description = "Идентификатор вики" },
        new RequestParam { Name = "space",     Value = Space,       Description = "Имя пространства" },
        new RequestParam { Name = "page",      Value = Page,        Description = "Имя страницы" },
        new RequestParam { Name = "className", Value = ObjectClass, Description = "Класс объекта (напр. XWiki.TagClass)",
            PossibleValues = ["XWiki.TagClass","XWiki.XWikiUsers","XWiki.XWikiGroups","XWiki.DocumentAttachmentBinding","XWiki.EditModeClass"] }
    ];

    /// <summary>
    /// Создаёт диалог параметров запроса с уже заполненным базовым URL и документацией.
    /// </summary>
    private RequestParamsDialog MakeDialog(
        string title,
        string urlTemplate,
        List<RequestParam> urlParams,
        List<RequestParam> queryParams,
        string? body = null,
        string? documentationUrl = null) =>
        new RequestParamsDialog(title, BaseUrl, urlTemplate, urlParams, queryParams, body, documentationUrl) { Owner = this };

    /// <summary>
    /// Возвращает ссылку на документацию для кнопки вопроса.
    /// </summary>
    /// <param name="method">HTTP-метод запроса.</param>
    /// <param name="urlTemplate">Шаблон URL запроса.</param>
    /// <returns>Фиксированная ссылка на документацию XWiki REST API.</returns>
    private static string GetDocumentationUrl(HttpMethod method, string urlTemplate)
    {
        return XWikiRestApiDocsBaseUrl;
    }

    /// <summary>
    /// Упрощённая перегрузка для GET-запросов без тела.
    /// </summary>
    private Task ExecuteAsync(string title, string urlTemplate,
        List<RequestParam> urlParams, List<RequestParam> queryParams) =>
        ExecuteAsync(title, urlTemplate, urlParams, queryParams, HttpMethod.Get, null);

    /// <summary>
    /// Отображает диалог параметров, выполняет HTTP-запрос и показывает окно ответа.
    /// </summary>
    /// <param name="dialogTitle">Заголовок диалога параметров.</param>
    /// <param name="urlTemplate">Шаблон URL запроса.</param>
    /// <param name="urlParams">Path-параметры запроса.</param>
    /// <param name="queryParams">Query-параметры запроса.</param>
    /// <param name="method">HTTP-метод запроса.</param>
    /// <param name="defaultBody">Тело запроса по умолчанию.</param>
    private async Task ExecuteAsync(
        string dialogTitle,
        string urlTemplate,
        List<RequestParam> urlParams,
        List<RequestParam> queryParams,
        HttpMethod method,
        string? defaultBody = null)
    {
        // Получает ссылку на документацию для текущего запроса.
        var documentationUrl = GetDocumentationUrl(method, urlTemplate);
        // Создаёт и отображает диалог редактирования параметров.
        var dialog = MakeDialog(dialogTitle, urlTemplate, urlParams, queryParams, defaultBody, documentationUrl);
        if (dialog.ShowDialog() != true) return;

        // Настраивает заголовок авторизации перед отправкой запроса.
        SetAuth();

        if (!await ValidateRequestAsync(urlTemplate, dialog.FinalUrlParams))
            return;

        // Собирает итоговый URL с уже подтверждёнными параметрами.
        var url = BuildUrl(BaseUrl, urlTemplate, dialog.FinalUrlParams, dialog.FinalQueryParams);
        // Получает итоговое тело запроса из диалога параметров.
        var body = dialog.FinalBody;

        // Хранит HTTP-ответ после выполнения запроса.
        HttpResponseMessage response;
        try
        {
            // Создаёт объект HTTP-запроса с нужным методом и URL.
            var request = new HttpRequestMessage(method, url);
            if (!string.IsNullOrWhiteSpace(body))
                // Подставляет JSON-тело запроса, если оно заполнено.
                request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            // Отправляет запрос на сервер XWiki.
            response = await _httpClient.SendAsync(request);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка запроса", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        // Считывает тело HTTP-ответа в строку.
        var responseText = await response.Content.ReadAsStringAsync();
        
        // Создаёт окно результата и показывает в нём исходный ответ API.
        var respWindow = new ResponseWindow(method.Method, url, response.StatusCode, responseText) { Owner = this };
        respWindow.Show();
    }


    // ── Wikis ──────────────────────────────────────────────────────────────────

    // Запрашивает список всех доступных вики.
    private async void BtnGetWikis_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync("GET Wikis — список всех вики", "/rest/wikis", [], []);

    // Запрашивает информацию по одной выбранной вики.
    private async void BtnGetWiki_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync("GET Wiki — информация о вики", "/rest/wikis/{wiki}", WikiParams(), []);

    // ── Spaces ─────────────────────────────────────────────────────────────────

    // Запрашивает список пространств внутри выбранной вики.
    private async void BtnGetSpaces_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "GET Spaces — список пространств",
            "/rest/wikis/{wiki}/spaces",
            WikiParams(),
            PaginationParams());

    // ── Pages ──────────────────────────────────────────────────────────────────

    // Запрашивает список страниц в выбранном пространстве.
    private async void BtnGetPages_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "GET Pages — список страниц пространства",
            "/rest/wikis/{wiki}/spaces/{space}/pages",
            WikiSpaceParams(),
            PaginationParams());

    // Запрашивает одну страницу вместе с дополнительными флагами включения данных.
    private async void BtnGetPage_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "GET Page — получить страницу",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}",
            WikiSpacePageParams(),
            [
                new RequestParam { Name = "prettyNames",  Value = "false", Description = "Включить отображаемые имена авторов и т.д.", PossibleValues = ["false","true"] },
                new RequestParam { Name = "objects",      Value = "false", Description = "Включить объекты страницы",                  PossibleValues = ["false","true"] },
                new RequestParam { Name = "class",        Value = "false", Description = "Включить определение класса",                PossibleValues = ["false","true"] },
                new RequestParam { Name = "attachments",  Value = "false", Description = "Включить метаданные вложений",              PossibleValues = ["false","true"] }
            ]);

    // Запрашивает дочерние страницы выбранного документа.
    private async void BtnGetPageChildren_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "GET Page Children — дочерние страницы",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/children",
            WikiSpacePageParams(),
            [
                new RequestParam { Name = "start",       Value = "0",           Description = "Смещение",                          PossibleValues = ["0","10","25"] },
                new RequestParam { Name = "number",      Value = "-1",          Description = "Макс. результатов (-1 = без лимита)", PossibleValues = ["-1","10","25","50"] },
                new RequestParam { Name = "prettyNames", Value = "false",       Description = "Включить отображаемые имена",        PossibleValues = ["false","true"] },
                new RequestParam { Name = "hierarchy",   Value = "nestedpages", Description = "Тип иерархии",                      PossibleValues = ["nestedpages","parentchild"] },
                new RequestParam { Name = "search",      Value = "",            Description = "Фильтр по имени или заголовку" }
            ]);

    // Запрашивает стандартную историю версий страницы через history endpoint.
    private async void BtnGetPageHistory_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "GET Page History — история версий страницы",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/history",
            WikiSpacePageParams(),
            PaginationParams());

    /// <summary>
    /// Выполняет кастомный запрос, который возвращает все версии документа в компактном JSON-формате.
    /// </summary>
    /// <param name="sender">Источник события.</param>
    /// <param name="e">Аргументы события.</param>
    private async void BtnGetDocumentVersions_Click(object sender, RoutedEventArgs e)
    {
        // Хранит шаблон history endpoint для списка версий документа.
        const string urlTemplate = "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/history";
        // Содержит query-параметры с лимитом "получить все версии".
        var queryParams = PaginationParams(numberDefault: "-1");
        // Содержит ссылку на документацию XWiki.
        var documentationUrl = GetDocumentationUrl(HttpMethod.Get, urlTemplate);
        // Создаёт диалог настройки параметров кастомного запроса.
        var dialog = MakeDialog(
            "Custom — версии документа с автором и датой",
            urlTemplate,
            WikiSpacePageParams(),
            queryParams,
            documentationUrl: documentationUrl);

        if (dialog.ShowDialog() != true)
            return;

        // Настраивает Basic Auth перед отправкой запроса.
        SetAuth();

        if (!await ValidateRequestAsync(urlTemplate, dialog.FinalUrlParams))
            return;

        // Собирает итоговый URL history endpoint.
        var url = BuildUrl(BaseUrl, urlTemplate, dialog.FinalUrlParams, dialog.FinalQueryParams);

        // Хранит HTTP-ответ history endpoint.
        HttpResponseMessage response;
        try
        {
            // Выполняет GET-запрос истории документа.
            response = await _httpClient.GetAsync(url);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка запроса", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        // Считывает исходный JSON-ответ сервера.
        var responseText = await response.Content.ReadAsStringAsync();
        // Преобразует ответ в компактный JSON со списком версий.
        var formattedResponse = response.IsSuccessStatusCode
            ? BuildDocumentVersionsResponse(responseText)
            : responseText;

        // Показывает окно результата кастомного запроса.
        var responseWindow = new ResponseWindow("GET", url, response.StatusCode, formattedResponse) { Owner = this };
        responseWindow.Show();
    }

    /// <summary>
    /// Выполняет прямой запрос конкретной версии документа по номеру версии.
    /// </summary>
    /// <param name="sender">Источник события.</param>
    /// <param name="e">Аргументы события.</param>
    private async void BtnGetDocumentVersion_Click(object sender, RoutedEventArgs e)
    {
        // Хранит шаблон endpoint для чтения одной версии документа.
        const string urlTemplate = "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/history/{version}";
        // Содержит ссылку на документацию XWiki.
        var documentationUrl = GetDocumentationUrl(HttpMethod.Get, urlTemplate);
        // Создаёт диалог ввода страницы и номера версии.
        var dialog = MakeDialog(
            "Custom — документ по версии",
            urlTemplate,
            WikiSpacePageVersionParams(),
            [],
            documentationUrl: documentationUrl);

        if (dialog.ShowDialog() != true)
            return;

        // Настраивает Basic Auth перед запросом версии документа.
        SetAuth();

        if (!await ValidateRequestAsync(urlTemplate, dialog.FinalUrlParams))
            return;

        // Собирает итоговый URL запроса версии.
        var url = BuildUrl(BaseUrl, urlTemplate, dialog.FinalUrlParams, dialog.FinalQueryParams);

        // Хранит HTTP-ответ по версии документа.
        HttpResponseMessage response;
        try
        {
            // Выполняет GET-запрос конкретной версии страницы.
            response = await _httpClient.GetAsync(url);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка запроса", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        // Считывает исходное тело ответа сервера.
        var responseText = await response.Content.ReadAsStringAsync();
        // Нормализует JSON-ответ по одной версии документа.
        var formattedResponse = response.IsSuccessStatusCode
            ? BuildDocumentVersionResponse(responseText)
            : responseText;

        // Показывает окно с данными конкретной версии документа.
        var responseWindow = new ResponseWindow("GET", url, response.StatusCode, formattedResponse) { Owner = this };
        responseWindow.Show();
    }

    // Создаёт или обновляет страницу через PUT-запрос.
    private async void BtnCreateOrUpdatePage_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "PUT Page — создать/обновить страницу",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}",
            WikiSpacePageParams(),
            [
                new RequestParam { Name = "minorRevision", Value = "false", Description = "Создать малую ревизию", PossibleValues = ["false","true"] }
            ],
            HttpMethod.Put,
            defaultBody: JsonSerializer.Serialize(new
            {
                title   = Page,
                syntax  = "xwiki/2.1",
                content = "== Заголовок ==\n\nТекст страницы."
            }, new JsonSerializerOptions { WriteIndented = true }));

    // Удаляет выбранную страницу через DELETE-запрос.
    private async void BtnDeletePage_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "DELETE Page — удалить страницу",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}",
            WikiSpacePageParams(), [], HttpMethod.Delete);

    // ── Tags ───────────────────────────────────────────────────────────────────

    // Запрашивает список всех тегов в выбранной вики.
    private async void BtnGetWikiTags_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync("GET Tags — все теги вики", "/rest/wikis/{wiki}/tags", WikiParams(), []);

    // Запрашивает теги конкретной страницы.
    private async void BtnGetPageTags_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "GET Page Tags — теги страницы",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/tags",
            WikiSpacePageParams(), []);

    // Добавляет тег к странице через PUT-запрос.
    private async void BtnAddPageTag_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "PUT Page Tags — добавить тег к странице",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/tags",
            WikiSpacePageParams(),
            [
                new RequestParam { Name = "minorRevision", Value = "false", Description = "Малая ревизия", PossibleValues = ["false","true"] }
            ],
            HttpMethod.Put,
            defaultBody: "{\n  \"tags\": [\n    { \"name\": \"mytag\" }\n  ]\n}");

    // ── Comments ───────────────────────────────────────────────────────────────

    // Запрашивает комментарии выбранной страницы.
    private async void BtnGetComments_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "GET Comments — комментарии страницы",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/comments",
            WikiSpacePageParams(),
            PaginationParams());

    // Добавляет комментарий к странице через POST-запрос.
    private async void BtnPostComment_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "POST Comment — добавить комментарий",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/comments",
            WikiSpacePageParams(), [],
            HttpMethod.Post,
            defaultBody: "{\n  \"text\": \"Текст комментария\"\n}");

    // ── Objects ────────────────────────────────────────────────────────────────

    // Запрашивает все объекты выбранной страницы.
    private async void BtnGetObjects_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "GET Objects — все объекты страницы",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/objects",
            WikiSpacePageParams(),
            PaginationParams());

    // Запрашивает объекты страницы, отфильтрованные по классу.
    private async void BtnGetObjectsByClass_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "GET Objects by Class — объекты заданного класса",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/objects/{className}",
            WikiSpacePageClassParams(),
            PaginationParams());

    // Запрашивает конкретный объект класса с номером 0.
    private async void BtnGetObject_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "GET Object — конкретный объект (номер 0)",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/objects/{className}/0",
            WikiSpacePageClassParams(), []);

    // Создаёт объект выбранного класса на странице.
    private async void BtnCreateObject_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "POST Object — создать объект",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/objects",
            WikiSpacePageParams(), [],
            HttpMethod.Post,
            defaultBody: JsonSerializer.Serialize(new
            {
                className  = ObjectClass,
                properties = new[] { new { name = "tags", value = "test,api" } }
            }, new JsonSerializerOptions { WriteIndented = true }));

    // Обновляет существующий объект класса с номером 0.
    private async void BtnUpdateObject_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "PUT Object — обновить объект (номер 0)",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/objects/{className}/0",
            WikiSpacePageClassParams(),
            [
                new RequestParam { Name = "minorRevision", Value = "false", Description = "Малая ревизия", PossibleValues = ["false","true"] }
            ],
            HttpMethod.Put,
            defaultBody: "{\n  \"properties\": [\n    { \"name\": \"tags\", \"value\": \"updated,api\" }\n  ]\n}");

    // Удаляет объект выбранного класса с номером 0.
    private async void BtnDeleteObject_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "DELETE Object — удалить объект (номер 0)",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/objects/{className}/0",
            WikiSpacePageClassParams(), [], HttpMethod.Delete);

    // Запрашивает свойства объекта выбранного класса.
    private async void BtnGetObjectProps_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "GET Object Properties — свойства объекта",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/objects/{className}/0/properties",
            WikiSpacePageClassParams(), []);

    // ── Attachments ────────────────────────────────────────────────────────────

    // Запрашивает список вложений текущей страницы.
    private async void BtnGetAttachments_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "GET Attachments — вложения страницы",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/attachments",
            WikiSpacePageParams(),
            PaginationParams());

    /// <summary>
    /// Запрашивает одно вложение страницы по имени файла.
    /// </summary>
    /// <param name="sender">Источник события.</param>
    /// <param name="e">Аргументы события.</param>
    private async void BtnGetAttachment_Click(object sender, RoutedEventArgs e)
    {
        // Создаёт базовый набор path-параметров страницы.
        var urlParams = WikiSpacePageParams();
        // Добавляет имя вложения в path-параметры запроса.
        urlParams.Add(new RequestParam { Name = "attachment", Value = Attachment, Description = "Имя файла вложения" });
        await ExecuteAsync(
            "GET Attachment — получить вложение",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/attachments/{attachment}",
            urlParams, []);
    }

    /// <summary>
    /// Загружает или обновляет вложение страницы.
    /// </summary>
    /// <param name="sender">Источник события.</param>
    /// <param name="e">Аргументы события.</param>
    private async void BtnUploadAttachment_Click(object sender, RoutedEventArgs e)
    {
        // Создаёт базовый набор path-параметров страницы.
        var urlParams = WikiSpacePageParams();
        // Добавляет имя вложения, подставляя test.txt как запасное значение.
        urlParams.Add(new RequestParam { Name = "attachment", Value = Attachment.Length > 0 ? Attachment : "test.txt", Description = "Имя файла вложения" });
        await ExecuteAsync(
            "PUT Attachment — загрузить/обновить вложение",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/attachments/{attachment}",
            urlParams, [],
            HttpMethod.Put,
            defaultBody: "Содержимое тестового файла (для реальных файлов используйте бинарный PUT)");
    }

    /// <summary>
    /// Удаляет вложение страницы по имени файла.
    /// </summary>
    /// <param name="sender">Источник события.</param>
    /// <param name="e">Аргументы события.</param>
    private async void BtnDeleteAttachment_Click(object sender, RoutedEventArgs e)
    {
        // Создаёт базовый набор path-параметров страницы.
        var urlParams = WikiSpacePageParams();
        // Добавляет имя удаляемого вложения.
        urlParams.Add(new RequestParam { Name = "attachment", Value = Attachment, Description = "Имя файла вложения" });
        await ExecuteAsync(
            "DELETE Attachment — удалить вложение",
            "/rest/wikis/{wiki}/spaces/{space}/pages/{page}/attachments/{attachment}",
            urlParams, [], HttpMethod.Delete);
    }

    // ── Classes ────────────────────────────────────────────────────────────────

    // Запрашивает список классов вики.
    private async void BtnGetClasses_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "GET Classes — список классов вики",
            "/rest/wikis/{wiki}/classes",
            WikiParams(),
            PaginationParams());

    /// <summary>
    /// Запрашивает определение одного класса XWiki.
    /// </summary>
    /// <param name="sender">Источник события.</param>
    /// <param name="e">Аргументы события.</param>
    private async void BtnGetClass_Click(object sender, RoutedEventArgs e)
    {
        // Создаёт базовый набор path-параметров по вики.
        var urlParams = WikiParams();
        // Добавляет имя класса в path-параметры запроса.
        urlParams.Add(new RequestParam
        {
            Name = "class", Value = ObjectClass, Description = "Имя класса",
            PossibleValues = ["XWiki.TagClass","XWiki.XWikiUsers","XWiki.XWikiGroups","XWiki.XWikiPreferences"]
        });
        await ExecuteAsync(
            "GET Class — определение класса",
            "/rest/wikis/{wiki}/classes/{class}",
            urlParams, []);
    }

    // ── Search & Query ─────────────────────────────────────────────────────────

    // Выполняет полнотекстовый поиск по XWiki.
    private async void BtnSearch_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "GET Search — полнотекстовый поиск",
            "/rest/wikis/{wiki}/search",
            WikiParams(),
            [
                new RequestParam { Name = "q",          Value = "",      Description = "Ключевые слова" },
                new RequestParam { Name = "scope",       Value = "title,content", Description = "Область поиска (через запятую)", PossibleValues = ["title","content","name","objects","title,content","name,title,content"] },
                new RequestParam { Name = "start",       Value = "0",     Description = "Смещение",              PossibleValues = ["0","10","25","50"] },
                new RequestParam { Name = "number",      Value = "25",    Description = "Макс. результатов",      PossibleValues = ["-1","10","25","50","100"] },
                new RequestParam { Name = "orderField",  Value = "",      Description = "Поле сортировки" },
                new RequestParam { Name = "order",       Value = "",      Description = "Направление сортировки", PossibleValues = ["","asc","desc"] },
                new RequestParam { Name = "distinct",    Value = "true",  Description = "Только уникальные",      PossibleValues = ["true","false"] },
                new RequestParam { Name = "prettyNames", Value = "false", Description = "Включить отображаемые имена", PossibleValues = ["false","true"] }
            ]);

    // Выполняет HQL/XWQL/SOLR-запрос через REST endpoint query.
    private async void BtnQuery_Click(object sender, RoutedEventArgs e) =>
        await ExecuteAsync(
            "GET Query — выполнить запрос HQL/XWQL/SOLR",
            "/rest/wikis/{wiki}/query",
            WikiParams(),
            [
                new RequestParam { Name = "q",           Value = "",      Description = "Текст запроса" },
                new RequestParam { Name = "type",        Value = "solr",  Description = "Тип запроса", PossibleValues = ["solr","xwql","hql","lucene"] },
                new RequestParam { Name = "start",       Value = "0",     Description = "Смещение",    PossibleValues = ["0","10","25"] },
                new RequestParam { Name = "number",      Value = "25",    Description = "Макс. результатов", PossibleValues = ["-1","10","25","50","100"] },
                new RequestParam { Name = "distinct",    Value = "true",  Description = "Только уникальные",  PossibleValues = ["true","false"] },
                new RequestParam { Name = "order",       Value = "",      Description = "Направление",        PossibleValues = ["","asc","desc"] },
                new RequestParam { Name = "prettyNames", Value = "false", Description = "Включить отображаемые имена", PossibleValues = ["false","true"] },
                new RequestParam { Name = "className",   Value = "",      Description = "Класс (для выборки свойств объектов)" }
            ]);

    // ── Users ──────────────────────────────────────────────────────────────────

    // Запрашивает список пользователей через fallback по страницам пространства XWiki.
    private async void BtnGetUsers_Click(object sender, RoutedEventArgs e) =>
        await ExecuteUsersListAsync();

    /// <summary>
    /// Запрашивает профиль одного пользователя по введённому идентификатору.
    /// </summary>
    /// <param name="sender">Источник события.</param>
    /// <param name="e">Аргументы события.</param>
    private async void BtnGetUser_Click(object sender, RoutedEventArgs e)
    {
        await ExecuteUserProfileAsync(UserId.Length > 0 ? UserId : TxtUsername.Text, "GET User — профиль пользователя");
    }

    // Запрашивает профиль текущего пользователя из поля логина.
    private async void BtnGetCurrentUser_Click(object sender, RoutedEventArgs e) =>
        await ExecuteUserProfileAsync(TxtUsername.Text, "GET Current User — текущий пользователь");

    /// <summary>
    /// Выполняет fallback-запрос списка пользователей через страницы пространства XWiki.
    /// </summary>
    private async Task ExecuteUsersListAsync()
    {
        // Хранит fallback endpoint списка страниц в пространстве XWiki.
        const string urlTemplate = "/rest/wikis/{wiki}/spaces/XWiki/pages";
        // Создаёт диалог настройки параметров списка пользователей.
        var dialog = MakeDialog(
            "GET Users — список пользователей",
            urlTemplate,
            WikiParams(),
            PaginationParams(),
            documentationUrl: XWikiRestApiDocsBaseUrl);

        if (dialog.ShowDialog() != true)
            return;

        // Настраивает Basic Auth перед запросом списка пользователей.
        SetAuth();

        // Собирает итоговый URL fallback-запроса.
        var url = BuildUrl(BaseUrl, urlTemplate, dialog.FinalUrlParams, dialog.FinalQueryParams);
        // Хранит HTTP-ответ списка страниц пространства XWiki.
        HttpResponseMessage response;
        try
        {
            // Выполняет GET-запрос списка страниц пространства XWiki.
            response = await _httpClient.GetAsync(url);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка запроса", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        // Считывает исходный JSON-ответ сервера.
        var responseText = await response.Content.ReadAsStringAsync();
        // Преобразует список страниц в компактный JSON профилей пользователей.
        var formattedResponse = response.IsSuccessStatusCode ? BuildUsersListResponse(responseText) : responseText;
        // Показывает окно результата для списка пользователей.
        var responseWindow = new ResponseWindow("GET", url, response.StatusCode, formattedResponse) { Owner = this };
        responseWindow.Show();
    }

    /// <summary>
    /// Выполняет fallback-запрос одного профиля пользователя через объект XWiki.XWikiUsers.
    /// </summary>
    /// <param name="userReference">Имя пользователя или ссылка на его страницу.</param>
    /// <param name="title">Заголовок диалога параметров.</param>
    private async Task ExecuteUserProfileAsync(string userReference, string title)
    {
        // Хранит fallback endpoint для чтения профиля пользователя.
        const string urlTemplate = "/rest/wikis/{wiki}/spaces/XWiki/pages/{userPage}/objects/XWiki.XWikiUsers/0";
        // Нормализует введённое имя пользователя до имени страницы профиля.
        var normalizedUserPage = NormalizeUserPageName(userReference);
        // Формирует path-параметры запроса профиля пользователя.
        var urlParams = new List<RequestParam>
        {
            new() { Name = "wiki", Value = Wiki, Description = "Идентификатор вики" },
            new() { Name = "userPage", Value = normalizedUserPage, Description = "Страница профиля пользователя, например guest или Admin" }
        };

        // Создаёт диалог настройки параметров запроса профиля.
        var dialog = MakeDialog(title, urlTemplate, urlParams, [], documentationUrl: XWikiRestApiDocsBaseUrl);
        if (dialog.ShowDialog() != true)
            return;

        if (string.IsNullOrWhiteSpace(GetParamValue(dialog.FinalUrlParams, "userPage")))
        {
            MessageBox.Show("Укажите идентификатор пользователя перед отправкой запроса.", "Не хватает параметра", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // Настраивает Basic Auth перед запросом профиля пользователя.
        SetAuth();

        // Собирает итоговый URL запроса профиля пользователя.
        var url = BuildUrl(BaseUrl, urlTemplate, dialog.FinalUrlParams, dialog.FinalQueryParams);
        // Хранит HTTP-ответ по профилю пользователя.
        HttpResponseMessage response;
        try
        {
            // Выполняет GET-запрос объекта XWiki.XWikiUsers.
            response = await _httpClient.GetAsync(url);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ошибка запроса", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        // Считывает исходный JSON-ответ сервера.
        var responseText = await response.Content.ReadAsStringAsync();
        // Преобразует ответ в компактный JSON профиля пользователя.
        var formattedResponse = response.IsSuccessStatusCode ? BuildUserProfileResponse(responseText) : responseText;
        // Показывает окно результата для одного пользователя.
        var responseWindow = new ResponseWindow("GET", url, response.StatusCode, formattedResponse) { Owner = this };
        responseWindow.Show();
    }

    // ── AI Generation ──────────────────────────────────────────────────────────

    private void BtnOpenAiWindow_Click(object sender, RoutedEventArgs e)
    {
        var aiWindow = new AiGenerationWindow(this) { Owner = this };
        aiWindow.Show();
    }
}
