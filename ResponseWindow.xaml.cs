using System.Net;
using System.Text.Json;
using System.Windows;

namespace XWikiApiTester;

/// <summary>
/// Окно отображения HTTP-ответа и информации о выполненном запросе.
/// </summary>
public partial class ResponseWindow : Window
{
    /// <summary>
    /// Инициализирует окно результата и заполняет его данными ответа.
    /// </summary>
    /// <param name="method">HTTP-метод выполненного запроса.</param>
    /// <param name="url">Итоговый URL запроса.</param>
    /// <param name="statusCode">HTTP-статус ответа.</param>
    /// <param name="responseBody">Текст тела ответа.</param>
    public ResponseWindow(string method, string url, HttpStatusCode statusCode, string responseBody)
    {
        InitializeComponent();

        // Показывает строку метода и URL в верхней части окна.
        TxtRequestInfo.Text = $"{method} {url}";

        // Преобразует enum статуса в числовой код HTTP.
        int code = (int)statusCode;
        // Заполняет видимый текст статуса ответа.
        TxtStatusCode.Text = $"{statusCode} ({code})";
        // Выбирает цвет статуса в зависимости от диапазона кода.
        TxtStatusCode.Foreground = code >= 200 && code < 300
            ? System.Windows.Media.Brushes.Green
            : code >= 400
                ? System.Windows.Media.Brushes.Red
                : System.Windows.Media.Brushes.OrangeRed;

        // Заполняет поле ответа уже форматированным текстом.
        TxtResponse.Text = FormatResponseBody(responseBody);
    }

    /// <summary>
    /// Форматирует JSON-ответ для удобного чтения, оставляя прочие форматы без изменений.
    /// </summary>
    /// <param name="responseBody">Исходное тело ответа.</param>
    /// <returns>Отформатированное или исходное тело ответа.</returns>
    private static string FormatResponseBody(string responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
            return responseBody;

        try
        {
            // Парсит тело ответа как JSON-документ.
            using var json = JsonDocument.Parse(responseBody);
            // Возвращает JSON с отступами для удобного чтения.
            return JsonSerializer.Serialize(json.RootElement, new JsonSerializerOptions
            {
                WriteIndented = true
            });
        }
        catch (JsonException)
        {
            // Возвращает исходный текст, если ответ не является JSON.
            return responseBody;
        }
    }

    /// <summary>
    /// Закрывает окно результата.
    /// </summary>
    /// <param name="sender">Источник события.</param>
    /// <param name="e">Аргументы события.</param>
    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    /// <summary>
    /// Копирует текст ответа в буфер обмена.
    /// </summary>
    /// <param name="sender">Источник события.</param>
    /// <param name="e">Аргументы события.</param>
    private void BtnCopy_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(TxtResponse.Text))
            // Помещает текущий текст ответа в системный буфер обмена.
            Clipboard.SetText(TxtResponse.Text);
    }
}
