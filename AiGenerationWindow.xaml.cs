using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using Microsoft.Win32;

namespace XWikiApiTester;

/// <summary>
/// Классы для десериализации JSON-ответа от LM Studio
/// </summary>
public class AiResponse
{
    [JsonPropertyName("pages")]
    public List<AiPage>? Pages { get; set; }
}

public class AiPage
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("parent")]
    public string? Parent { get; set; }

    [JsonPropertyName("content")]
    public string? Content { get; set; }

    [JsonPropertyName("attachments")]
    public List<AiAttachment>? Attachments { get; set; }
}

[JsonConverter(typeof(AiAttachmentJsonConverter))]
public class AiAttachment
{
    [JsonPropertyName("filename")]
    public string? Filename { get; set; }

    [JsonPropertyName("textContent")]
    public string? TextContent { get; set; }

    [JsonPropertyName("sourcePath")]
    public string? SourcePath { get; set; }

    [JsonPropertyName("contentType")]
    public string? ContentType { get; set; }

    [JsonPropertyName("description")]
    public string? Description { get; set; }
}

public class AiAttachmentJsonConverter : JsonConverter<AiAttachment>
{
    public override AiAttachment? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
            return null;

        if (reader.TokenType == JsonTokenType.String)
        {
            var value = reader.GetString();
            return string.IsNullOrWhiteSpace(value)
                ? new AiAttachment()
                : new AiAttachment
                {
                    Filename = Path.GetFileName(value),
                    SourcePath = value.Replace('\\', '/')
                };
        }

        if (reader.TokenType != JsonTokenType.StartObject)
            throw new JsonException("Ожидался объект или строка в attachments.");

        using var document = JsonDocument.ParseValue(ref reader);
        var root = document.RootElement;
        var sourcePath = GetString(root, "sourcePath", "path", "file", "relativePath");

        return new AiAttachment
        {
            Filename = GetString(root, "filename", "fileName", "name") ?? (string.IsNullOrWhiteSpace(sourcePath) ? null : Path.GetFileName(sourcePath)),
            TextContent = GetString(root, "textContent", "content", "body"),
            SourcePath = sourcePath?.Replace('\\', '/'),
            ContentType = GetString(root, "contentType", "mimeType", "mediaType"),
            Description = GetString(root, "description", "caption", "summary", "alt")
        };
    }

    public override void Write(Utf8JsonWriter writer, AiAttachment value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();

        if (!string.IsNullOrWhiteSpace(value.Filename))
            writer.WriteString("filename", value.Filename);

        if (!string.IsNullOrWhiteSpace(value.TextContent))
            writer.WriteString("textContent", value.TextContent);

        if (!string.IsNullOrWhiteSpace(value.SourcePath))
            writer.WriteString("sourcePath", value.SourcePath);

        if (!string.IsNullOrWhiteSpace(value.ContentType))
            writer.WriteString("contentType", value.ContentType);

        if (!string.IsNullOrWhiteSpace(value.Description))
            writer.WriteString("description", value.Description);

        writer.WriteEndObject();
    }

    private static string? GetString(JsonElement element, params string[] propertyNames)
    {
        foreach (var property in element.EnumerateObject())
        {
            if (!propertyNames.Any(name => string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase)))
                continue;

            return property.Value.ValueKind == JsonValueKind.String
                ? property.Value.GetString()
                : property.Value.ToString();
        }

        return null;
    }
}

public class XWikiPageDocument
{
    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("content")]
    public string? Content { get; set; }
}

public class ProjectFileSnapshot
{
    public required string RelativePath { get; init; }

    public required string Content { get; init; }
}

public class ProjectAssetSnapshot
{
    public required string FullPath { get; init; }

    public required string RelativePath { get; init; }

    public required string FileName { get; init; }

    public required string ContentType { get; init; }

    public bool IsImage { get; init; }

    public long Size { get; init; }
}

public class XWikiPageListItem
{
    public required string Name { get; init; }

    public string? Title { get; init; }

    public string DisplayText => string.IsNullOrWhiteSpace(Title) || string.Equals(Title, Name, StringComparison.Ordinal)
        ? Name
        : $"{Title} ({Name})";
}

/// <summary>
/// Окно генерации контента через LM Studio и автоматической отправки в XWiki.
/// </summary>
public partial class AiGenerationWindow : Window
{
    private readonly MainWindow _mainWindow;
    private readonly HttpClient _lmClient;
    private const string LmStudioDummyApiKey = "lm-studio";
    private const int MinGeneratedContentLength = 200;
    private const int XWikiPageFetchBatchSize = 200;
    private const int MaxProjectAttachmentBytes = 15 * 1024 * 1024;
    private const int MaxProjectDocumentationPageContentLength = 9000;
    private const int MaxRootDocumentationPageContentLength = 4500;
    private const int MaxVisionImagesToDescribe = 10;
    private const int MaxVisionImageBytes = 4 * 1024 * 1024;
    private const int ProjectChunkCharacterLimit = 48000;
    private const int ProjectFileSegmentCharacterLimit = 12000;
    private static readonly JsonSerializerOptions AiResponseJsonOptions = CreateAiResponseJsonOptions();
    private static readonly HashSet<string> ExcludedProjectDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git",
        ".idea",
        ".vs",
        "bin",
        "coverage",
        "node_modules",
        "obj",
        "packages",
        "TestResults"
    };

    private static readonly HashSet<string> BinaryFileExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".7z",
        ".avi",
        ".bmp",
        ".class",
        ".db",
        ".dll",
        ".doc",
        ".docx",
        ".eot",
        ".exe",
        ".gif",
        ".gz",
        ".ico",
        ".jar",
        ".jpeg",
        ".jpg",
        ".mp3",
        ".mp4",
        ".nupkg",
        ".pdf",
        ".pdb",
        ".png",
        ".ppt",
        ".pptx",
        ".rar",
        ".so",
        ".sqlite",
        ".suo",
        ".tar",
        ".ttf",
        ".vsix",
        ".wav",
        ".webp",
        ".woff",
        ".woff2",
        ".xlsx",
        ".xls",
        ".zip"
    };

    private static readonly HashSet<string> ProjectImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".bmp",
        ".gif",
        ".jpeg",
        ".jpg",
        ".png",
        ".svg",
        ".webp"
    };

    private static readonly HashSet<string> ProjectAttachableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".bmp",
        ".csv",
        ".doc",
        ".docx",
        ".gif",
        ".jpeg",
        ".jpg",
        ".json",
        ".log",
        ".md",
        ".pdf",
        ".png",
        ".ppt",
        ".pptx",
        ".svg",
        ".txt",
        ".webp",
        ".xls",
        ".xlsx",
        ".xml",
        ".yaml",
        ".yml",
        ".zip"
    };

    private static readonly string[] ProjectAssetFolderKeywords =
    [
        "/assets/",
        "/doc/",
        "/docs/",
        "/image/",
        "/images/",
        "/manual/",
        "/screen/",
        "/screens/",
        "/screenshot/",
        "/screenshots/"
    ];

    public AiGenerationWindow(MainWindow mainWindow)
    {
        InitializeComponent();
        _mainWindow = mainWindow;
        // Используем отдельный клиент, чтобы не мешать заголовки Basic Auth от XWiki.
        _lmClient = new HttpClient();
        // Убирает ограничение по времени ожидания ответа от LM Studio.
        _lmClient.Timeout = System.Threading.Timeout.InfiniteTimeSpan;
        TxtProjectRootPage.Text = string.IsNullOrWhiteSpace(TxtProjectRootPage.Text)
            ? "ProjectDocumentation"
            : TxtProjectRootPage.Text.Trim();
    }

    private void Log(string message)
    {
        TxtLog.AppendText($"[{DateTime.Now:HH:mm:ss}] {message}\n");
        TxtLog.ScrollToEnd();
    }

    private static string CleanAiText(string rawText)
    {
        var cleaned = rawText.Trim();
        if (cleaned.StartsWith("```json", StringComparison.OrdinalIgnoreCase)) cleaned = cleaned.Substring(7);
        else if (cleaned.StartsWith("```", StringComparison.OrdinalIgnoreCase)) cleaned = cleaned.Substring(3);

        cleaned = cleaned.TrimEnd();
        if (cleaned.EndsWith("```", StringComparison.OrdinalIgnoreCase)) cleaned = cleaned.Substring(0, cleaned.Length - 3);
        return cleaned.Trim();
    }

    private HttpRequestMessage CreateChatCompletionRequest(string endpoint, object payload)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {LmStudioDummyApiKey}");
        return request;
    }

    private Task<string> SendChatCompletionAsync(
        string endpoint,
        string model,
        string systemPrompt,
        string userPrompt,
        CancellationToken cancellationToken,
        double temperature = 0.7)
        => SendChatCompletionAsync(endpoint, model, systemPrompt, (object)userPrompt, cancellationToken, temperature);

    private async Task<string> SendChatCompletionAsync(
        string endpoint,
        string model,
        string systemPrompt,
        object userContent,
        CancellationToken cancellationToken,
        double temperature = 0.7)
    {
        var requestPayload = new
        {
            model,
            messages = new object[]
            {
                new { role = "system", content = (object)systemPrompt },
                new { role = "user", content = userContent }
            },
            temperature
        };

        using var request = CreateChatCompletionRequest(endpoint, requestPayload);
        using var response = await _lmClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        var responseString = await response.Content.ReadAsStringAsync(cancellationToken);
        using var jsonDoc = JsonDocument.Parse(responseString);
        return jsonDoc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString() ?? string.Empty;
    }

    private static JsonSerializerOptions CreateAiResponseJsonOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        options.Converters.Add(new AiAttachmentJsonConverter());
        return options;
    }

    private static bool NeedsDetailedContent(AiPage page) =>
        string.IsNullOrWhiteSpace(page.Content) || page.Content.Trim().Length < MinGeneratedContentLength;

    private static string BuildStructureSystemPrompt()
    {
        return @"Вы — генератор контента для XWiki. По запросу пользователя вы должны сгенерировать структуру страниц, подстраниц и вложений в формате JSON.
Ожидаемый формат JSON:
{
  ""pages"": [
    {
      ""name"": ""КороткоеИмяСтраницыНаЛатинице"",
      ""title"": ""Отображаемый заголовок"",
      ""parent"": ""ИмяРодительскойСтраницыЕслиЕсть"",
      ""content"": ""Полный текст страницы в синтаксисе XWiki 2.1"",
      ""attachments"": [
        {
          ""filename"": ""example.txt"",
          ""textContent"": ""Содержимое файла""
        }
      ]
    }
  ]
}
Требования к каждой странице:
- поле content обязательно и не должно быть пустым
- content должен быть содержательным: минимум 4 абзаца или секции
- attachments, если они есть, возвращайте массивом объектов, а не строками
- для текстовых вложений используйте формат {""filename"":""..."",""textContent"":""...""}
- для файлов проекта используйте формат {""filename"":""..."",""sourcePath"":""relative/path/from/project"",""contentType"":""mime/type"",""description"":""краткое описание""}
- используйте синтаксис XWiki 2.1: заголовки, списки, таблицы, блоки кода, предупреждения или макросы там, где уместно
- наполняйте страницы практическими объяснениями, примерами, шагами и рекомендациями по теме
- не возвращайте страницы-заглушки с одной-двумя строками
В parent указывайте только name родительской страницы без пространства. Если страница корневая, не передавайте parent или передайте null.
Верните ТОЛЬКО валидный JSON без маркдаун-оберток и без лишнего текста. Избегайте неэкранированных переносов строк в JSON.";
    }

    private static string BuildPageContentSystemPrompt()
    {
        return @"Вы пишете содержимое одной страницы для XWiki.
Верните только содержимое страницы в синтаксисе XWiki 2.1, без JSON, без пояснений и без markdown-оберток.
Требования:
- содержимое должно быть подробным и практически полезным
- используйте несколько секций с заголовками
- добавляйте списки, таблицы или блоки кода, если это помогает раскрыть тему
- не пишите вводные фразы вроде 'Вот содержимое страницы'
- итоговый текст должен быть готов к публикации в XWiki";
    }

        private static string BuildProjectChunkSummarySystemPrompt()
        {
                return @"Вы анализируете исходный код проекта по частям.
На входе будет список файлов проекта и содержимое одного чанка файлов.
Верните краткую, но конкретную техническую сводку на русском языке.
Требования:
- опирайтесь только на предоставленные файлы
- перечислите назначение файлов и компонентов из чанка
- отметьте ключевые классы, окна, сервисы, методы, HTTP-интеграции, конфигурацию и пользовательские сценарии
- фиксируйте важные детали для будущей документации: сборка, зависимости, ограничения, точки расширения
- не придумывайте сведения, которых нет в коде";
        }

        private static string BuildProjectDocumentationSystemPrompt(string rootPageName, string projectTitle, int minPageCount)
        {
                return $@"Вы создаёте пакет документации проекта для публикации в XWiki.
Верните только валидный JSON в формате:
{{
    ""pages"": [
        {{
            ""name"": ""ShortPageName"",
            ""title"": ""Заголовок страницы"",
            ""parent"": null,
            ""content"": ""Полное содержимое страницы в синтаксисе XWiki 2.1"",
            ""attachments"": []
        }}
    ]
}}
Требования:
- первая корневая страница обязана иметь name = ""{rootPageName}""
- title корневой страницы должен описывать проект ""{projectTitle}""
- создайте не меньше {minPageCount} страниц документации
- делайте много дочерних подстраниц, а не несколько больших страниц
- для дочерних страниц parent указывайте ""{rootPageName}"" или name другой страницы из набора
- attachments возвращайте только массивом объектов. Допустимые поля: filename, sourcePath, textContent, contentType, description
- если нужно приложить файл из проекта, указывайте sourcePath как путь относительно корня проекта
- для изображений и скриншотов из проекта можно использовать sourcePath и description; в content страницы ссылайтесь на такие вложения через синтаксис XWiki
- корневая страница должна быть обзорной и короткой, только навигация, назначение проекта и ссылки на дочерние темы
- не делайте большие страницы: если тема разрастается, разбивайте её на 2-5 дочерних страниц
- каждая страница должна раскрывать одну узкую тему; архитектуру, модули, конфигурацию, сборку, интеграции и эксплуатацию выносите в отдельные дочерние страницы
- длина обычной страницы должна быть меньше {MaxProjectDocumentationPageContentLength} символов, а корневой страницы меньше {MaxRootDocumentationPageContentLength} символов
- содержание страниц должно быть подробным и готовым к публикации в XWiki
- используйте только подтверждённые по входным данным сведения; если информации не хватает, явно отметьте это в тексте страницы
- осветите назначение проекта, архитектуру, основные компоненты, интеграции, сборку, конфигурацию и сопровождение
- не добавляйте markdown-обёртки, комментарии или текст вне JSON";
        }

        private static string BuildProjectDocumentationRebalanceSystemPrompt(string rootPageName, string projectTitle, int minPageCount)
        {
                return $@"Вы перерабатываете структуру документации проекта для XWiki.
Верните только валидный JSON в формате:
{{
    ""pages"": [
        {{
            ""name"": ""ShortPageName"",
            ""title"": ""Заголовок страницы"",
            ""parent"": null,
            ""content"": ""Полное содержимое страницы в синтаксисе XWiki 2.1"",
            ""attachments"": []
        }}
    ]
}}
Требования:
- корневая страница обязана иметь name = ""{rootPageName}""
- итоговый набор должен содержать не меньше {minPageCount} страниц
- делайте множество дочерних подстраниц под корневой страницей и при необходимости под тематическими страницами
- сохраните и при необходимости перераспределите attachments между страницами; attachments возвращайте только массивом объектов
- нельзя оставлять большие страницы: всё, что больше {MaxProjectDocumentationPageContentLength} символов, разбивайте на несколько дочерних страниц
- корневая страница должна быть короткой, обзорной и не длиннее {MaxRootDocumentationPageContentLength} символов
- сохраните всё полезное покрытие тем, но перераспределите материал по более мелким страницам
- parent указывайте только через name страницы из набора
- верните только JSON без пояснений";
        }

    private async Task EnsureDetailedPageContentAsync(IEnumerable<AiPage> pages, string endpoint, string model, string topic, CancellationToken cancellationToken)
    {
        foreach (var page in pages.Where(NeedsDetailedContent))
        {
            var pageTitle = page.Title ?? page.Name ?? "Untitled";
            Log($"Генерируем подробное содержимое для страницы '{pageTitle}'...");

            var pagePrompt = new StringBuilder()
                .AppendLine($"Общая тема набора страниц: {topic}")
                .AppendLine($"Имя страницы: {page.Name}")
                .AppendLine($"Заголовок страницы: {pageTitle}")
                .AppendLine($"Родительская страница: {(string.IsNullOrWhiteSpace(page.Parent) ? "корневая" : page.Parent)}")
                .AppendLine("Нужно сгенерировать полное содержимое этой страницы.")
                .AppendLine("Сделайте страницу самодостаточной: объяснения, пошаговые инструкции, примеры, рекомендации, типичные ошибки.")
                .AppendLine("Используйте синтаксис XWiki 2.1.");

            if (page.Attachments is { Count: > 0 })
            {
                pagePrompt.AppendLine("Связанные вложения страницы:");
                foreach (var attachment in page.Attachments.Where(attachment => attachment != null))
                {
                    var attachmentName = attachment.Filename ?? attachment.SourcePath ?? "attachment";
                    var attachmentDescription = string.IsNullOrWhiteSpace(attachment.Description) ? string.Empty : $" — {attachment.Description}";
                    pagePrompt.AppendLine($"- {attachmentName}{attachmentDescription}");
                }
            }

            var generatedContent = await SendChatCompletionAsync(
                endpoint,
                model,
                BuildPageContentSystemPrompt(),
                pagePrompt.ToString(),
                cancellationToken);

            page.Content = CleanAiText(generatedContent);
            Log($"Подробное содержимое для страницы '{pageTitle}' подготовлено.");
        }
    }

    private void SetBusyState(bool isBusy)
    {
        RootTabs.IsEnabled = !isBusy;
        ProgressIndicator.Visibility = isBusy ? Visibility.Visible : Visibility.Hidden;
    }

    private string BuildPageUrl(string pageName) =>
        $"{_mainWindow.BaseUrl}/rest/wikis/{Uri.EscapeDataString(_mainWindow.Wiki)}/spaces/{Uri.EscapeDataString(_mainWindow.Space)}/pages/{Uri.EscapeDataString(pageName)}?media=json";

    private static string BuildPageRevisionSystemPrompt()
    {
        return @"Вы редактируете существующую страницу XWiki.
На входе будет текущий текст страницы и инструкция пользователя.
Нужно вернуть обновлённое полное содержимое страницы в синтаксисе XWiki 2.1.
Требования:
- верните только финальное содержимое страницы, без JSON и без пояснений
- сохраните полезные части текущей страницы, если они не противоречат инструкции
- внесите изменения по запросу пользователя аккуратно и полно
- улучшайте структуру: заголовки, списки, таблицы, блоки кода там, где это уместно
- результат должен быть готов к сохранению в XWiki";
    }

    private async Task<XWikiPageDocument> FetchCurrentPageAsync(string pageName, CancellationToken cancellationToken)
    {
        var pageUrl = BuildPageUrl(pageName);
        Log($"Получаем текущую страницу XWiki: {pageUrl}");

        _mainWindow.SetAuth();
        using var response = await _mainWindow.ApiClient.GetAsync(pageUrl, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException($"Не удалось получить страницу '{pageName}'. HTTP {(int)response.StatusCode}: {errorBody}");
        }

        var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
        var pageDocument = JsonSerializer.Deserialize<XWikiPageDocument>(responseText, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        return pageDocument ?? throw new InvalidOperationException("XWiki вернул пустой ответ при чтении страницы.");
    }

    private async Task UpdateCurrentPageAsync(string pageName, string title, string updatedContent, CancellationToken cancellationToken)
    {
        var pageUrl = BuildPageUrl(pageName);
        var payload = new
        {
            title = string.IsNullOrWhiteSpace(title) ? pageName : title,
            syntax = "xwiki/2.1",
            content = updatedContent
        };

        _mainWindow.SetAuth();
        using var request = new HttpRequestMessage(HttpMethod.Put, pageUrl)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };

        using var response = await _mainWindow.ApiClient.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new InvalidOperationException($"Не удалось обновить страницу '{pageName}'. HTTP {(int)response.StatusCode}: {errorBody}");
        }
    }

    private async Task<List<string>> FetchLmStudioModelsAsync(string apiBaseUrl, CancellationToken cancellationToken)
    {
        var modelsUrl = apiBaseUrl + "/models";
        Log($"Запрашиваем список моделей: {modelsUrl}");

        using var response = await _lmClient.GetAsync(modelsUrl, cancellationToken);
        response.EnsureSuccessStatusCode();

        var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
        using var jsonDoc = JsonDocument.Parse(responseText);

        if (!jsonDoc.RootElement.TryGetProperty("data", out var dataElement)
            || dataElement.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("LM Studio не вернул массив data в ответе /v1/models.");

        return dataElement
            .EnumerateArray()
            .Select(item => item.TryGetProperty("id", out var idElement) ? idElement.GetString() : null)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Cast<string>()
            .ToList();
    }

    private async Task<List<XWikiPageListItem>> FetchSpacePagesAsync(CancellationToken cancellationToken)
    {
        var pages = new List<XWikiPageListItem>();
        var start = 0;

        _mainWindow.SetAuth();

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var pagesUrl = $"{_mainWindow.BaseUrl}/rest/wikis/{Uri.EscapeDataString(_mainWindow.Wiki)}/spaces/{Uri.EscapeDataString(_mainWindow.Space)}/pages?start={start}&number={XWikiPageFetchBatchSize}&media=json";
            Log($"Запрашиваем список страниц пространства: {pagesUrl}");

            using var response = await _mainWindow.ApiClient.GetAsync(pagesUrl, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync(cancellationToken);
                throw new InvalidOperationException($"Не удалось получить список страниц пространства '{_mainWindow.Space}'. HTTP {(int)response.StatusCode}: {errorBody}");
            }

            var responseText = await response.Content.ReadAsStringAsync(cancellationToken);
            using var document = JsonDocument.Parse(responseText);

            if (!document.RootElement.TryGetProperty("pageSummaries", out var pageSummaries)
                || pageSummaries.ValueKind != JsonValueKind.Array)
            {
                throw new InvalidOperationException("XWiki не вернул массив pageSummaries при запросе списка страниц.");
            }

            var batch = pageSummaries
                .EnumerateArray()
                .Select(item => new XWikiPageListItem
                {
                    Name = item.TryGetProperty("name", out var nameElement) ? nameElement.GetString() ?? string.Empty : string.Empty,
                    Title = item.TryGetProperty("title", out var titleElement) ? titleElement.GetString() : null
                })
                .Where(item => !string.IsNullOrWhiteSpace(item.Name))
                .ToList();

            pages.AddRange(batch);

            if (batch.Count < XWikiPageFetchBatchSize)
                break;

            start += XWikiPageFetchBatchSize;
        }

        return pages
            .GroupBy(page => page.Name, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .OrderBy(page => page.Title ?? page.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(page => page.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void SetComboSelection(IEnumerable<XWikiPageListItem> pages, string preferredPageName, System.Windows.Controls.ComboBox comboBox)
    {
        var selectedItem = pages.FirstOrDefault(page => string.Equals(page.Name, preferredPageName, StringComparison.OrdinalIgnoreCase))
            ?? pages.FirstOrDefault();

        comboBox.SelectedItem = selectedItem;
    }

    private async Task LoadPagesIntoComboAsync(System.Windows.Controls.ComboBox comboBox, string preferredPageName, CancellationToken cancellationToken)
    {
        var pages = await FetchSpacePagesAsync(cancellationToken);
        comboBox.ItemsSource = pages;
        SetComboSelection(pages, preferredPageName, comboBox);
        var selectedItem = comboBox.SelectedItem as XWikiPageListItem;
        Log($"Получен список страниц пространства: {pages.Count}. {(selectedItem == null ? "Выбор не установлен." : $"Выбрана страница '{selectedItem.Name}'.")}");
    }

    private Task LoadProjectParentPagesAsync(CancellationToken cancellationToken) =>
        LoadPagesIntoComboAsync(CmbProjectParentPage, _mainWindow.PageName, cancellationToken);

    private Task LoadGenerateRootPagesAsync(CancellationToken cancellationToken) =>
        LoadPagesIntoComboAsync(CmbGenerateRootPage, _mainWindow.PageName, cancellationToken);

    private Task LoadRevisionPagesAsync(CancellationToken cancellationToken) =>
        LoadPagesIntoComboAsync(CmbRevisionPage, _mainWindow.PageName, cancellationToken);

    private async Task PublishPagesToXWikiAsync(
        IEnumerable<AiPage> pages,
        string? rootParentPageName,
        string? rootPageName,
        IReadOnlyDictionary<string, ProjectAssetSnapshot>? projectAssets,
        CancellationToken cancellationToken)
    {
        _mainWindow.SetAuth();

        foreach (var page in pages)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(page.Name))
                continue;

            var pageUrl = BuildPageUrl(page.Name);
            var effectiveParentName = string.Equals(page.Name, rootPageName, StringComparison.OrdinalIgnoreCase)
                ? rootParentPageName
                : string.IsNullOrWhiteSpace(page.Parent) && rootPageName == null
                    ? rootParentPageName
                    : page.Parent;
            var parentRef = string.IsNullOrWhiteSpace(effectiveParentName) ? string.Empty : $"{_mainWindow.Space}.{effectiveParentName}";
            var xwikiPayload = new
            {
                title = page.Title ?? page.Name,
                parent = parentRef,
                syntax = "xwiki/2.1",
                content = page.Content ?? string.Empty
            };

            using var xwikiReq = new HttpRequestMessage(HttpMethod.Put, pageUrl)
            {
                Content = new StringContent(JsonSerializer.Serialize(xwikiPayload), Encoding.UTF8, "application/json")
            };

            using var xwikiRes = await _mainWindow.ApiClient.SendAsync(xwikiReq, cancellationToken);
            Log($"Страница '{page.Name}' (parent: '{page.Parent}') — {(xwikiRes.IsSuccessStatusCode ? "Создана" : $"Ошибка {xwikiRes.StatusCode}")}");

            if (page.Attachments == null || !xwikiRes.IsSuccessStatusCode)
                continue;

            foreach (var attachment in page.Attachments)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (string.IsNullOrWhiteSpace(attachment.Filename))
                    continue;

                var attachmentUrl = $"{_mainWindow.BaseUrl}/rest/wikis/{Uri.EscapeDataString(_mainWindow.Wiki)}/spaces/{Uri.EscapeDataString(_mainWindow.Space)}/pages/{Uri.EscapeDataString(page.Name)}/attachments/{Uri.EscapeDataString(attachment.Filename)}?media=json";
                HttpContent attachmentContent;

                if (!string.IsNullOrWhiteSpace(attachment.SourcePath)
                    && projectAssets != null
                    && projectAssets.TryGetValue(NormalizeRelativePath(attachment.SourcePath), out var projectAsset))
                {
                    var bytes = await File.ReadAllBytesAsync(projectAsset.FullPath, cancellationToken);
                    var byteArrayContent = new ByteArrayContent(bytes);
                    byteArrayContent.Headers.ContentType = new MediaTypeHeaderValue(attachment.ContentType ?? projectAsset.ContentType);
                    attachmentContent = byteArrayContent;
                }
                else
                {
                    attachmentContent = new StringContent(attachment.TextContent ?? string.Empty, Encoding.UTF8, attachment.ContentType ?? "text/plain");
                }

                using var attachmentReq = new HttpRequestMessage(HttpMethod.Put, attachmentUrl)
                {
                    Content = attachmentContent
                };

                using var attachmentRes = await _mainWindow.ApiClient.SendAsync(attachmentReq, cancellationToken);
                Log($"  -> Вложение '{attachment.Filename}' — {(attachmentRes.IsSuccessStatusCode ? "Загружено" : $"Ошибка {attachmentRes.StatusCode}")}");
            }
        }
    }

    private static string NormalizeTextContent(string content) => content.Replace("\r\n", "\n");

    private static string DecodeTextContent(byte[] bytes)
    {
        if (bytes.Length == 0)
            return string.Empty;

        if (Array.IndexOf(bytes, (byte)0) >= 0)
            throw new InvalidDataException("Файл содержит бинарные данные.");

        try
        {
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Default.GetString(bytes);
        }
    }

    private static bool IsMostlyText(string content)
    {
        if (string.IsNullOrEmpty(content))
            return true;

        var suspiciousCharacters = content.Count(ch => char.IsControl(ch) && ch != '\r' && ch != '\n' && ch != '\t');
        return suspiciousCharacters <= Math.Max(8, content.Length / 100);
    }

    private static string SanitizePageName(string? value, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value))
            return fallback;

        var builder = new StringBuilder(value.Length);
        foreach (var ch in value.Trim())
        {
            if (char.IsLetterOrDigit(ch))
            {
                builder.Append(ch);
                continue;
            }

            if (ch is '-' or '_')
                builder.Append(ch);
        }

        return builder.Length == 0 ? fallback : builder.ToString();
    }

    private static string MakeUniquePageName(string baseName, ISet<string> usedNames)
    {
        if (usedNames.Add(baseName))
            return baseName;

        var index = 2;
        while (!usedNames.Add(baseName + index))
            index++;

        return baseName + index;
    }

    private static bool HasExcludedDirectory(string relativePath)
    {
        var segments = relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        return segments.Take(Math.Max(0, segments.Length - 1)).Any(ExcludedProjectDirectories.Contains);
    }

    private static bool IsProjectAssetCandidate(string relativePath)
    {
        var normalizedPath = "/" + relativePath.Replace('\\', '/').Trim('/') + "/";
        var extension = Path.GetExtension(relativePath);

        return ProjectAttachableExtensions.Contains(extension)
            || ProjectAssetFolderKeywords.Any(keyword => normalizedPath.Contains(keyword, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsProjectImage(string relativePath) => ProjectImageExtensions.Contains(Path.GetExtension(relativePath));

    private static string NormalizeRelativePath(string? path) => (path ?? string.Empty).Trim().Replace('\\', '/').TrimStart('/');

    private static string GetContentType(string filePath)
    {
        return Path.GetExtension(filePath).ToLowerInvariant() switch
        {
            ".bmp" => "image/bmp",
            ".csv" => "text/csv",
            ".gif" => "image/gif",
            ".jpeg" => "image/jpeg",
            ".jpg" => "image/jpeg",
            ".json" => "application/json",
            ".log" => "text/plain",
            ".md" => "text/markdown",
            ".pdf" => "application/pdf",
            ".png" => "image/png",
            ".ppt" => "application/vnd.ms-powerpoint",
            ".pptx" => "application/vnd.openxmlformats-officedocument.presentationml.presentation",
            ".svg" => "image/svg+xml",
            ".txt" => "text/plain",
            ".webp" => "image/webp",
            ".xls" => "application/vnd.ms-excel",
            ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ".xml" => "application/xml",
            ".yaml" => "application/yaml",
            ".yml" => "application/yaml",
            ".zip" => "application/zip",
            _ => "application/octet-stream"
        };
    }

    private async Task<List<ProjectAssetSnapshot>> ReadProjectAssetsAsync(string projectPath, CancellationToken cancellationToken)
    {
        var assets = new List<ProjectAssetSnapshot>();

        foreach (var filePath in Directory.EnumerateFiles(projectPath, "*", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var relativePath = Path.GetRelativePath(projectPath, filePath).Replace('\\', '/');
            if (HasExcludedDirectory(relativePath) || !IsProjectAssetCandidate(relativePath))
                continue;

            FileInfo fileInfo;
            try
            {
                fileInfo = new FileInfo(filePath);
            }
            catch (Exception)
            {
                continue;
            }

            if (!fileInfo.Exists || fileInfo.Length > MaxProjectAttachmentBytes)
                continue;

            assets.Add(new ProjectAssetSnapshot
            {
                FullPath = filePath,
                RelativePath = relativePath,
                FileName = Path.GetFileName(filePath),
                ContentType = GetContentType(filePath),
                IsImage = IsProjectImage(relativePath),
                Size = fileInfo.Length
            });
        }

        return assets;
    }

    private static string BuildProjectAssetCatalog(IEnumerable<ProjectAssetSnapshot> assets)
    {
        var builder = new StringBuilder();
        foreach (var asset in assets.OrderBy(asset => asset.RelativePath, StringComparer.OrdinalIgnoreCase))
        {
            builder.AppendLine($"- {asset.RelativePath} | {asset.ContentType} | {(asset.IsImage ? "image" : "file")} | {asset.Size} bytes");
        }

        return builder.Length == 0 ? "<нет подходящих вложений>" : builder.ToString().TrimEnd();
    }

    private static object[] BuildVisionUserContent(string prompt, string dataUrl) =>
    [
        new { type = "text", text = prompt },
        new { type = "image_url", image_url = new { url = dataUrl } }
    ];

    private async Task<Dictionary<string, string>> DescribeProjectImagesAsync(
        string endpoint,
        string model,
        string projectTitle,
        IReadOnlyList<ProjectAssetSnapshot> assets,
        CancellationToken cancellationToken)
    {
        var imageAssets = assets
            .Where(asset => asset.IsImage && asset.Size <= MaxVisionImageBytes)
            .OrderBy(asset => asset.RelativePath.Contains("/screen/", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(asset => asset.RelativePath, StringComparer.OrdinalIgnoreCase)
            .Take(MaxVisionImagesToDescribe)
            .ToList();

        var descriptions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (imageAssets.Count == 0)
            return descriptions;

        Log($"Готовим описания изображений проекта: {imageAssets.Count} шт.");

        foreach (var asset in imageAssets)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var imageBytes = await File.ReadAllBytesAsync(asset.FullPath, cancellationToken);
                var dataUrl = $"data:{asset.ContentType};base64,{Convert.ToBase64String(imageBytes)}";
                var description = await SendChatCompletionAsync(
                    endpoint,
                    model,
                    "Вы анализируете изображение проекта и готовите краткое описание для технической документации. Опишите только то, что реально видно на изображении.",
                    BuildVisionUserContent($"Проект: {projectTitle}. Изображение: {asset.RelativePath}. Опишите, что видно на картинке, какие экраны или элементы интерфейса присутствуют, и чем изображение полезно для документации. Ответьте на русском в 2-4 предложениях.", dataUrl),
                    cancellationToken,
                    0.2);

                descriptions[asset.RelativePath] = CleanAiText(description);
            }
            catch (Exception ex)
            {
                Log($"Описание изображений пропущено: модель или сервер не приняли изображение '{asset.RelativePath}'. {ex.Message}");
                break;
            }
        }

        return descriptions;
    }

    private static string BuildProjectImageDescriptionsSection(IReadOnlyDictionary<string, string> descriptions)
    {
        if (descriptions.Count == 0)
            return "<описания изображений недоступны или изображения отсутствуют>";

        var builder = new StringBuilder();
        foreach (var item in descriptions.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
        {
            builder.AppendLine($"- {item.Key}: {item.Value}");
        }

        return builder.ToString().TrimEnd();
    }

    private async Task<List<ProjectFileSnapshot>> ReadProjectSnapshotAsync(string projectPath, CancellationToken cancellationToken)
    {
        if (!Directory.Exists(projectPath))
            throw new DirectoryNotFoundException($"Папка проекта не найдена: {projectPath}");

        var files = new List<ProjectFileSnapshot>();
        var skippedFiles = 0;

        foreach (var filePath in Directory.EnumerateFiles(projectPath, "*", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var relativePath = Path.GetRelativePath(projectPath, filePath).Replace('\\', '/');
            if (HasExcludedDirectory(relativePath) || BinaryFileExtensions.Contains(Path.GetExtension(filePath)))
            {
                skippedFiles++;
                continue;
            }

            try
            {
                var bytes = await File.ReadAllBytesAsync(filePath, cancellationToken);
                var content = DecodeTextContent(bytes);
                if (!IsMostlyText(content))
                {
                    skippedFiles++;
                    continue;
                }

                files.Add(new ProjectFileSnapshot
                {
                    RelativePath = relativePath,
                    Content = NormalizeTextContent(content)
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or DecoderFallbackException)
            {
                skippedFiles++;
            }
        }

        Log($"Сканирование проекта завершено. Прочитано файлов: {files.Count}, пропущено бинарных/служебных: {skippedFiles}.");

        if (files.Count == 0)
            throw new InvalidOperationException("В выбранной папке не найдено доступных текстовых файлов проекта.");

        return files;
    }

    private static string BuildProjectTree(IEnumerable<ProjectFileSnapshot> files)
    {
        var builder = new StringBuilder();
        foreach (var file in files.OrderBy(item => item.RelativePath, StringComparer.OrdinalIgnoreCase))
            builder.AppendLine(file.RelativePath);

        return builder.ToString().TrimEnd();
    }

    private static List<string> BuildProjectContentChunks(IEnumerable<ProjectFileSnapshot> files)
    {
        var segments = new List<string>();

        foreach (var file in files)
        {
            var content = string.IsNullOrEmpty(file.Content) ? "<empty file>" : file.Content;
            var totalParts = Math.Max(1, (content.Length + ProjectFileSegmentCharacterLimit - 1) / ProjectFileSegmentCharacterLimit);

            for (var partIndex = 0; partIndex < totalParts; partIndex++)
            {
                var start = partIndex * ProjectFileSegmentCharacterLimit;
                var length = Math.Min(ProjectFileSegmentCharacterLimit, content.Length - start);
                var partContent = content.Substring(start, length);

                var segmentBuilder = new StringBuilder()
                    .AppendLine($"FILE: {file.RelativePath}");

                if (totalParts > 1)
                    segmentBuilder.AppendLine($"PART: {partIndex + 1}/{totalParts}");

                segmentBuilder
                    .AppendLine("CONTENT:")
                    .AppendLine(partContent)
                    .AppendLine();

                segments.Add(segmentBuilder.ToString());
            }
        }

        var chunks = new List<string>();
        var chunkBuilder = new StringBuilder();

        foreach (var segment in segments)
        {
            if (chunkBuilder.Length > 0 && chunkBuilder.Length + segment.Length > ProjectChunkCharacterLimit)
            {
                chunks.Add(chunkBuilder.ToString().TrimEnd());
                chunkBuilder.Clear();
            }

            chunkBuilder.Append(segment);
        }

        if (chunkBuilder.Length > 0)
            chunks.Add(chunkBuilder.ToString().TrimEnd());

        return chunks;
    }

    private async Task<List<string>> BuildProjectChunkSummariesAsync(
        string endpoint,
        string model,
        string projectName,
        string projectTree,
        IReadOnlyList<ProjectFileSnapshot> files,
        CancellationToken cancellationToken)
    {
        var chunks = BuildProjectContentChunks(files);
        var summaries = new List<string>(chunks.Count);

        Log($"Файлы проекта разбиты на {chunks.Count} чанков для анализа.");

        for (var index = 0; index < chunks.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Log($"Анализируем чанк {index + 1} из {chunks.Count}...");

            var summaryPrompt = new StringBuilder()
                .AppendLine($"Проект: {projectName}")
                .AppendLine($"Чанк: {index + 1}/{chunks.Count}")
                .AppendLine()
                .AppendLine("Список файлов проекта:")
                .AppendLine(projectTree)
                .AppendLine()
                .AppendLine("Содержимое текущего чанка:")
                .AppendLine(chunks[index])
                .ToString();

            var summary = await SendChatCompletionAsync(
                endpoint,
                model,
                BuildProjectChunkSummarySystemPrompt(),
                summaryPrompt,
                cancellationToken,
                0.2);

            summaries.Add(CleanAiText(summary));
        }

        return summaries;
    }

    private static int CalculateMinimumProjectDocumentationPageCount(int chunkSummaryCount)
    {
        return Math.Clamp(chunkSummaryCount + 4, 6, 18);
    }

    private static bool RequiresProjectDocumentationRebalance(IEnumerable<AiPage> pages, string rootPageName, int minPageCount)
    {
        var materializedPages = pages.ToList();
        if (materializedPages.Count < minPageCount)
            return true;

        foreach (var page in materializedPages)
        {
            var contentLength = page.Content?.Trim().Length ?? 0;
            var isRootPage = string.Equals(page.Name, rootPageName, StringComparison.OrdinalIgnoreCase);

            if (isRootPage && contentLength > MaxRootDocumentationPageContentLength)
                return true;

            if (!isRootPage && contentLength > MaxProjectDocumentationPageContentLength)
                return true;
        }

        return false;
    }

    private static string SerializePagesForPrompt(IEnumerable<AiPage> pages)
    {
        return JsonSerializer.Serialize(new AiResponse
        {
            Pages = pages.ToList()
        }, new JsonSerializerOptions
        {
            WriteIndented = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        });
    }

    private static List<AiAttachment>? NormalizeAttachments(IEnumerable<AiAttachment>? attachments)
    {
        if (attachments == null)
            return null;

        var normalized = attachments
            .Where(attachment => attachment != null)
            .Select(attachment => new AiAttachment
            {
                Filename = string.IsNullOrWhiteSpace(attachment.Filename)
                    ? (string.IsNullOrWhiteSpace(attachment.SourcePath) ? null : Path.GetFileName(NormalizeRelativePath(attachment.SourcePath)))
                    : Path.GetFileName(attachment.Filename),
                TextContent = attachment.TextContent,
                SourcePath = string.IsNullOrWhiteSpace(attachment.SourcePath) ? null : NormalizeRelativePath(attachment.SourcePath),
                ContentType = attachment.ContentType,
                Description = attachment.Description
            })
            .Where(attachment => !string.IsNullOrWhiteSpace(attachment.Filename)
                || !string.IsNullOrWhiteSpace(attachment.SourcePath)
                || !string.IsNullOrWhiteSpace(attachment.TextContent))
            .ToList();

        return normalized.Count == 0 ? null : normalized;
    }

    private static AiResponse DeserializeAiResponse(string content)
    {
        var result = JsonSerializer.Deserialize<AiResponse>(content, AiResponseJsonOptions);
        return result ?? new AiResponse();
    }

    private async Task<List<AiPage>> RebalanceProjectDocumentationPagesAsync(
        IReadOnlyList<AiPage> pages,
        string endpoint,
        string model,
        string projectTitle,
        string rootPageName,
        int minPageCount,
        CancellationToken cancellationToken)
    {
        Log("Пакет документации содержит слишком большие страницы или слишком мало подстраниц. Выполняем переразбиение...");

        var oversizedPages = pages
            .Select(page => new
            {
                Page = page,
                Length = page.Content?.Trim().Length ?? 0,
                IsRoot = string.Equals(page.Name, rootPageName, StringComparison.OrdinalIgnoreCase)
            })
            .Where(item => item.Length > (item.IsRoot ? MaxRootDocumentationPageContentLength : MaxProjectDocumentationPageContentLength))
            .ToList();

        var rebalancePrompt = new StringBuilder()
            .AppendLine($"Проект: {projectTitle}")
            .AppendLine($"Корневая страница: {rootPageName}")
            .AppendLine($"Минимальное количество страниц: {minPageCount}")
            .AppendLine()
            .AppendLine("Нужно переработать текущий пакет документации. Основная цель: вместо больших страниц сделать много дочерних подстраниц.")
            .AppendLine();

        if (oversizedPages.Count > 0)
        {
            rebalancePrompt.AppendLine("Страницы, которые нужно разбить:");
            foreach (var oversizedPage in oversizedPages)
                rebalancePrompt.AppendLine($"- {oversizedPage.Page.Name} / {oversizedPage.Page.Title}: {oversizedPage.Length} символов");

            rebalancePrompt.AppendLine();
        }

        rebalancePrompt
            .AppendLine("Текущий пакет страниц:")
            .AppendLine(SerializePagesForPrompt(pages))
            .ToString();

        var rebalancedContent = await SendChatCompletionAsync(
            endpoint,
            model,
            BuildProjectDocumentationRebalanceSystemPrompt(rootPageName, projectTitle, minPageCount),
            rebalancePrompt.ToString(),
            cancellationToken,
            0.2);

        var normalizedContent = CleanAiText(rebalancedContent);
        var aiData = DeserializeAiResponse(normalizedContent);

        if (aiData?.Pages == null || aiData.Pages.Count == 0)
            throw new InvalidOperationException("ИИ не смог переразбить документацию на дочерние подстраницы.");

        return aiData.Pages;
    }

    private static List<AiPage> NormalizeProjectDocumentationPages(IEnumerable<AiPage> pages, string rootPageName, string projectTitle)
    {
        var normalizedPages = pages
            .Where(page => !string.IsNullOrWhiteSpace(page.Name) || !string.IsNullOrWhiteSpace(page.Title) || !string.IsNullOrWhiteSpace(page.Content))
            .Select(page => new AiPage
            {
                Name = page.Name,
                Title = page.Title,
                Parent = page.Parent,
                Content = page.Content,
                Attachments = NormalizeAttachments(page.Attachments)
            })
            .ToList();

        if (normalizedPages.Count == 0)
            throw new InvalidOperationException("ИИ не вернул страницы документации проекта.");

        var rootPage = normalizedPages.FirstOrDefault(page => string.Equals(page.Name, rootPageName, StringComparison.OrdinalIgnoreCase));
        if (rootPage == null)
        {
            rootPage = normalizedPages[0];
            rootPage.Name = rootPageName;
            rootPage.Parent = null;
            rootPage.Title ??= $"Документация проекта {projectTitle}";
        }

        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var nameMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var page in normalizedPages)
        {
            var originalName = string.IsNullOrWhiteSpace(page.Name) ? page.Title ?? rootPageName : page.Name;
            var sanitizedName = string.Equals(page.Name, rootPageName, StringComparison.OrdinalIgnoreCase)
                ? rootPageName
                : MakeUniquePageName(SanitizePageName(originalName, rootPageName), usedNames);

            if (string.Equals(sanitizedName, rootPageName, StringComparison.OrdinalIgnoreCase))
                usedNames.Add(rootPageName);

            page.Name = sanitizedName;
            nameMap[originalName] = sanitizedName;
        }

        foreach (var page in normalizedPages)
        {
            if (string.Equals(page.Name, rootPageName, StringComparison.OrdinalIgnoreCase))
            {
                page.Parent = null;
                continue;
            }

            if (string.IsNullOrWhiteSpace(page.Parent))
            {
                page.Parent = rootPageName;
                continue;
            }

            var parentName = nameMap.TryGetValue(page.Parent, out var mappedParent)
                ? mappedParent
                : SanitizePageName(page.Parent, rootPageName);

            page.Parent = string.Equals(parentName, page.Name, StringComparison.OrdinalIgnoreCase)
                ? rootPageName
                : parentName;
        }

        return normalizedPages;
    }

    private void DisplayModels(IEnumerable<string> modelIds)
    {
        LstAvailableModels.Items.Clear();
        foreach (var modelId in modelIds)
            LstAvailableModels.Items.Add(modelId);
    }

    private async Task<string> ResolveLmStudioModelAsync(string apiBaseUrl, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(_mainWindow.LmStudioModel))
            return _mainWindow.LmStudioModel;

        var modelId = (await FetchLmStudioModelsAsync(apiBaseUrl, cancellationToken)).FirstOrDefault();

        return modelId ?? throw new InvalidOperationException("В LM Studio нет загруженных моделей. Загрузите модель и повторите попытку.");
    }

    private bool TryValidateTargetUrls(string apiBaseUrl, out string? validationError)
    {
        validationError = null;

        if (!Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out var lmUri))
        {
            validationError = "Не удалось распознать URL LM Studio/OpenAI-compatible API.";
            return false;
        }

        if (!Uri.TryCreate(_mainWindow.BaseUrl, UriKind.Absolute, out var wikiUri))
        {
            validationError = "Не удалось распознать Wiki URL. Проверьте адрес XWiki.";
            return false;
        }

        if (string.Equals(wikiUri.Authority, lmUri.Authority, StringComparison.OrdinalIgnoreCase)
            && string.Equals(wikiUri.AbsolutePath.TrimEnd('/'), lmUri.AbsolutePath[..^"/v1".Length], StringComparison.OrdinalIgnoreCase))
        {
            validationError = "Wiki URL указывает на тот же сервер, что и LM Studio. Для XWiki нужен адрес сайта XWiki, а для ИИ отдельный OpenAI-compatible API URL.";
            return false;
        }

        return true;
    }

    private async void BtnCheckLmStudio_Click(object sender, RoutedEventArgs e)
    {
        TxtLog.Clear();
        var apiBaseUrl = _mainWindow.LmStudioApiBaseUrl;

        if (!TryValidateTargetUrls(apiBaseUrl, out var validationError))
        {
            Log(validationError ?? "Ошибка конфигурации URL.");
            MessageBox.Show(validationError ?? "Ошибка конфигурации URL.", "Ошибка конфигурации", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            SetBusyState(true);
            Log($"OpenAI-compatible base URL: {apiBaseUrl}");

            using var cts = new CancellationTokenSource();
            var models = await FetchLmStudioModelsAsync(apiBaseUrl, cts.Token);
            DisplayModels(models);

            if (models.Count == 0)
            {
                Log("LM Studio доступен, но список моделей пуст.");
                return;
            }

            Log($"LM Studio доступен. Найдено моделей: {models.Count}");

            if (string.IsNullOrWhiteSpace(_mainWindow.LmStudioModel))
            {
                _mainWindow.SetLmStudioModel(models[0]);
                Log($"Поле Model было пустым. Подставлена первая модель: {models[0]}");
            }
        }
        catch (Exception ex)
        {
            DisplayModels(Array.Empty<string>());
            Log($"Не удалось получить список моделей: {ex.Message}");
            MessageBox.Show(ex.Message, "Ошибка LM Studio", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private void LstAvailableModels_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (LstAvailableModels.SelectedItem is not string selectedModel || string.IsNullOrWhiteSpace(selectedModel))
            return;

        _mainWindow.SetLmStudioModel(selectedModel);
        Log($"Выбрана модель: {selectedModel}");
    }

    private void BtnUseSelectedModel_Click(object sender, RoutedEventArgs e)
    {
        if (LstAvailableModels.SelectedItem is not string selectedModel || string.IsNullOrWhiteSpace(selectedModel))
        {
            MessageBox.Show("Сначала выберите модель из списка.", "LM Studio", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        _mainWindow.SetLmStudioModel(selectedModel);
        Log($"Модель '{selectedModel}' сохранена в главном окне.");
    }

    private async void BtnLoadProjectParentPages_Click(object sender, RoutedEventArgs e)
    {
        TxtLog.Clear();

        try
        {
            SetBusyState(true);
            using var cts = new CancellationTokenSource();
            await LoadProjectParentPagesAsync(cts.Token);
        }
        catch (Exception ex)
        {
            Log($"Не удалось получить список страниц: {ex.Message}");
            MessageBox.Show(ex.Message, "Ошибка XWiki", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private async void BtnLoadGeneratePages_Click(object sender, RoutedEventArgs e)
    {
        TxtLog.Clear();

        try
        {
            SetBusyState(true);
            using var cts = new CancellationTokenSource();
            await LoadGenerateRootPagesAsync(cts.Token);
        }
        catch (Exception ex)
        {
            Log($"Не удалось получить список страниц: {ex.Message}");
            MessageBox.Show(ex.Message, "Ошибка XWiki", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private async void BtnLoadRevisionPages_Click(object sender, RoutedEventArgs e)
    {
        TxtLog.Clear();

        try
        {
            SetBusyState(true);
            using var cts = new CancellationTokenSource();
            await LoadRevisionPagesAsync(cts.Token);
        }
        catch (Exception ex)
        {
            Log($"Не удалось получить список страниц: {ex.Message}");
            MessageBox.Show(ex.Message, "Ошибка XWiki", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private void BtnBrowseProject_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Выбор папки проекта для документирования"
        };

        if (dialog.ShowDialog() != true)
            return;

        TxtProjectPath.Text = dialog.FolderName;
        TxtProjectRootPage.Text = SanitizePageName(Path.GetFileName(dialog.FolderName), "ProjectDocumentation");
        Log($"Выбрана папка проекта: {dialog.FolderName}");
    }

    private async void BtnRevisePage_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtRevisionPrompt.Text))
        {
            MessageBox.Show("Введите инструкцию для корректировки страницы.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SetBusyState(true);
        TxtLog.Clear();

        var apiBaseUrl = _mainWindow.LmStudioApiBaseUrl;
        if (!TryValidateTargetUrls(apiBaseUrl, out var validationError))
        {
            Log(validationError ?? "Ошибка конфигурации URL.");
            MessageBox.Show(validationError ?? "Ошибка конфигурации URL.", "Ошибка конфигурации", MessageBoxButton.OK, MessageBoxImage.Warning);
            SetBusyState(false);
            return;
        }

        try
        {
            using var cts = new CancellationTokenSource();
            var model = await ResolveLmStudioModelAsync(apiBaseUrl, cts.Token);
            var selectedPageName = (CmbRevisionPage.SelectedItem as XWikiPageListItem)?.Name ?? _mainWindow.PageName;
            var currentPage = await FetchCurrentPageAsync(selectedPageName, cts.Token);
            var currentTitle = string.IsNullOrWhiteSpace(currentPage.Title) ? selectedPageName : currentPage.Title;
            var currentContent = currentPage.Content ?? string.Empty;

            Log($"Используем модель: {model}");
            Log($"Корректируем страницу '{currentTitle}' по промту.");

            var revisionPrompt = new StringBuilder()
                .AppendLine($"Wiki: {_mainWindow.Wiki}")
                .AppendLine($"Space: {_mainWindow.Space}")
                .AppendLine($"Page: {selectedPageName}")
                .AppendLine($"Title: {currentTitle}")
                .AppendLine()
                .AppendLine("Инструкция пользователя:")
                .AppendLine(TxtRevisionPrompt.Text.Trim())
                .AppendLine()
                .AppendLine("Текущее содержимое страницы:")
                .AppendLine(currentContent)
                .ToString();

            var revisedContent = await SendChatCompletionAsync(
                _mainWindow.LmStudioEndpoint,
                model,
                BuildPageRevisionSystemPrompt(),
                revisionPrompt,
                cts.Token);

            revisedContent = CleanAiText(revisedContent);
            if (string.IsNullOrWhiteSpace(revisedContent))
                throw new InvalidOperationException("ИИ вернул пустое содержимое после корректировки страницы.");

            await UpdateCurrentPageAsync(selectedPageName, currentTitle ?? selectedPageName, revisedContent, cts.Token);
            Log($"Страница '{currentTitle}' успешно обновлена через ИИ.");
        }
        catch (Exception ex)
        {
            Log($"Произошла ошибка: {ex.Message}");
            MessageBox.Show(ex.Message, "Ошибка корректировки страницы", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private async void BtnGenerate_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtPrompt.Text))
        {
            MessageBox.Show("Введите запрос для ИИ.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SetBusyState(true);
        TxtLog.Clear();
        var apiBaseUrl = _mainWindow.LmStudioApiBaseUrl;
        if (!TryValidateTargetUrls(apiBaseUrl, out var validationError))
        {
            Log(validationError ?? "Ошибка конфигурации URL.");
            MessageBox.Show(validationError ?? "Ошибка конфигурации URL.", "Ошибка конфигурации", MessageBoxButton.OK, MessageBoxImage.Warning);
            SetBusyState(false);
            return;
        }

        // Получает актуальный endpoint LM Studio из главного окна.
        var lmStudioEndpoint = _mainWindow.LmStudioEndpoint;
        Log($"OpenAI-compatible base URL: {apiBaseUrl}");
        Log($"Endpoint chat completions: {lmStudioEndpoint}");

        try
        {
            using var cts = new CancellationTokenSource();
            var model = await ResolveLmStudioModelAsync(apiBaseUrl, cts.Token);
            var selectedRootPageName = (CmbGenerateRootPage.SelectedItem as XWikiPageListItem)?.Name;
            Log($"Используем модель: {model}");
            if (!string.IsNullOrWhiteSpace(selectedRootPageName))
                Log($"Корневая страница для размещения: {selectedRootPageName}");

            // 1. Отправляем запрос в ИИ за общей структурой и первичным содержимым страниц.
            var aiContent = await SendChatCompletionAsync(
                lmStudioEndpoint,
                model,
                BuildStructureSystemPrompt(),
                TxtPrompt.Text,
                cts.Token);

            aiContent = CleanAiText(aiContent);

            Log("Ответ от ИИ получен. Начинаем создание в XWiki...");
            var aiData = DeserializeAiResponse(aiContent);
            if (aiData?.Pages == null || aiData.Pages.Count == 0)
            {
                Log("ИИ не вернул ни одной страницы в правильном формате JSON.");
                return;
            }

            await EnsureDetailedPageContentAsync(aiData.Pages, lmStudioEndpoint, model, TxtPrompt.Text, cts.Token);

            await PublishPagesToXWikiAsync(aiData.Pages, selectedRootPageName, null, null, cts.Token);
            Log("\nГенерация и загрузка успешно завершены!");
        }
        catch (Exception ex)
        {
            Log($"Произошла ошибка: {ex.Message}");
        }
        finally
        {
            SetBusyState(false);
        }
    }

    private async void BtnGenerateProjectDocs_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(TxtProjectPath.Text))
        {
            MessageBox.Show("Укажите папку проекта для чтения файлов.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (string.IsNullOrWhiteSpace(TxtProjectDocPrompt.Text))
        {
            MessageBox.Show("Введите промт для документации проекта.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (CmbProjectParentPage.SelectedItem is not XWikiPageListItem selectedParentPage)
        {
            MessageBox.Show("Сначала получите список страниц и выберите родительскую страницу для проекта.", "Внимание", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        SetBusyState(true);
        TxtLog.Clear();

        var apiBaseUrl = _mainWindow.LmStudioApiBaseUrl;
        if (!TryValidateTargetUrls(apiBaseUrl, out var validationError))
        {
            Log(validationError ?? "Ошибка конфигурации URL.");
            MessageBox.Show(validationError ?? "Ошибка конфигурации URL.", "Ошибка конфигурации", MessageBoxButton.OK, MessageBoxImage.Warning);
            SetBusyState(false);
            return;
        }

        try
        {
            using var cts = new CancellationTokenSource();
            var projectPath = TxtProjectPath.Text.Trim();
            var projectTitle = new DirectoryInfo(projectPath).Name;
            var rootPageName = SanitizePageName(projectTitle, "ProjectDocumentation");
            TxtProjectRootPage.Text = rootPageName;
            var model = await ResolveLmStudioModelAsync(apiBaseUrl, cts.Token);
            var lmStudioEndpoint = _mainWindow.LmStudioEndpoint;

            Log($"Используем модель: {model}");
            Log($"Читаем проект из папки: {projectPath}");
            Log($"Родительская страница для документации: {selectedParentPage.Name}");
            Log($"Внутри неё будет создана страница проекта: {rootPageName}");

            var projectFiles = await ReadProjectSnapshotAsync(projectPath, cts.Token);
            var projectAssets = await ReadProjectAssetsAsync(projectPath, cts.Token);
            var projectAssetMap = projectAssets.ToDictionary(asset => NormalizeRelativePath(asset.RelativePath), StringComparer.OrdinalIgnoreCase);
            var projectTree = BuildProjectTree(projectFiles);
            var projectAssetCatalog = BuildProjectAssetCatalog(projectAssets);
            var imageDescriptions = await DescribeProjectImagesAsync(lmStudioEndpoint, model, projectTitle, projectAssets, cts.Token);
            var chunkSummaries = await BuildProjectChunkSummariesAsync(
                lmStudioEndpoint,
                model,
                projectTitle,
                projectTree,
                projectFiles,
                cts.Token);
            var minPageCount = CalculateMinimumProjectDocumentationPageCount(chunkSummaries.Count);

            Log($"Сводки по чанкам подготовлены: {chunkSummaries.Count}.");
            Log("Формируем итоговый пакет XWiki-страниц по проекту...");

            var finalPrompt = new StringBuilder()
                .AppendLine($"Название проекта: {projectTitle}")
                .AppendLine($"Путь к проекту: {projectPath}")
                .AppendLine($"Родительская страница в XWiki: {selectedParentPage.Name}")
                .AppendLine($"Корневая страница документации: {rootPageName}")
                .AppendLine()
                .AppendLine("Дополнительные инструкции пользователя:")
                .AppendLine(TxtProjectDocPrompt.Text.Trim())
                .AppendLine()
                .AppendLine("Доступные файлы проекта для вложений:")
                .AppendLine(projectAssetCatalog)
                .AppendLine()
                .AppendLine("Описание изображений проекта, доступных для использования в документации:")
                .AppendLine(BuildProjectImageDescriptionsSection(imageDescriptions))
                .AppendLine()
                .AppendLine("Структура проекта:")
                .AppendLine(projectTree)
                .AppendLine();

            for (var index = 0; index < chunkSummaries.Count; index++)
            {
                finalPrompt
                    .AppendLine($"Сводка чанка {index + 1}:")
                    .AppendLine(chunkSummaries[index])
                    .AppendLine();
            }

            var aiContent = await SendChatCompletionAsync(
                lmStudioEndpoint,
                model,
                BuildProjectDocumentationSystemPrompt(rootPageName, projectTitle, minPageCount),
                finalPrompt.ToString(),
                cts.Token,
                0.3);

            aiContent = CleanAiText(aiContent);

            var aiData = DeserializeAiResponse(aiContent);
            if (aiData?.Pages == null || aiData.Pages.Count == 0)
                throw new InvalidOperationException("ИИ не вернул страницы документации в ожидаемом JSON-формате.");

            var normalizedPages = NormalizeProjectDocumentationPages(aiData.Pages, rootPageName, projectTitle);
            if (RequiresProjectDocumentationRebalance(normalizedPages, rootPageName, minPageCount))
            {
                var rebalancedPages = await RebalanceProjectDocumentationPagesAsync(
                    normalizedPages,
                    lmStudioEndpoint,
                    model,
                    projectTitle,
                    rootPageName,
                    minPageCount,
                    cts.Token);

                normalizedPages = NormalizeProjectDocumentationPages(rebalancedPages, rootPageName, projectTitle);
            }

            await EnsureDetailedPageContentAsync(normalizedPages, lmStudioEndpoint, model, TxtProjectDocPrompt.Text.Trim(), cts.Token);
            await PublishPagesToXWikiAsync(normalizedPages, selectedParentPage.Name, rootPageName, projectAssetMap, cts.Token);

            Log("Документация проекта успешно опубликована в XWiki.");
        }
        catch (Exception ex)
        {
            Log($"Произошла ошибка: {ex.Message}");
            MessageBox.Show(ex.Message, "Ошибка генерации документации", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            SetBusyState(false);
        }
    }
}