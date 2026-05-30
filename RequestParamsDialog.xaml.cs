using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text;
using System.Windows;

namespace XWikiApiTester;

/// <summary>
/// Диалог редактирования path/query-параметров и тела запроса перед отправкой.
/// </summary>
public partial class RequestParamsDialog : Window
{
    // Хранит базовый URL сервера для предпросмотра итогового запроса.
    private readonly string _baseUrl;

    // Хранит ссылку на документацию, открываемую по кнопке вопроса.
    private readonly string? _documentationUrl;

    // Хранит шаблон пути REST-запроса с placeholder-параметрами.
    private readonly string _urlTemplate;

    // Хранит редактируемые path-параметры запроса.
    private readonly ObservableCollection<RequestParam> _urlParams;

    // Хранит редактируемые query-параметры запроса.
    private readonly ObservableCollection<RequestParam> _queryParams;

    /// <summary>
    /// Возвращает итоговые значения path-параметров после подтверждения диалога.
    /// </summary>
    public IReadOnlyList<RequestParam> FinalUrlParams => _urlParams;

    /// <summary>
    /// Возвращает итоговые значения query-параметров после подтверждения диалога.
    /// </summary>
    public IReadOnlyList<RequestParam> FinalQueryParams => _queryParams;

    /// <summary>
    /// Возвращает итоговый текст тела запроса после подтверждения диалога.
    /// </summary>
    public string? FinalBody { get; private set; }

    /// <summary>
    /// Инициализирует диалог параметров REST-запроса.
    /// </summary>
    /// <param name="title">Заголовок диалога.</param>
    /// <param name="baseUrl">Базовый адрес XWiki.</param>
    /// <param name="urlTemplate">Шаблон пути запроса.</param>
    /// <param name="urlParams">Набор path-параметров.</param>
    /// <param name="queryParams">Набор query-параметров.</param>
    /// <param name="defaultBody">Текст тела запроса по умолчанию.</param>
    /// <param name="documentationUrl">Ссылка на документацию XWiki.</param>
    public RequestParamsDialog(
        string title,
        string baseUrl,
        string urlTemplate,
        IEnumerable<RequestParam> urlParams,
        IEnumerable<RequestParam> queryParams,
        string? defaultBody = null,
        string? documentationUrl = null)
    {
        InitializeComponent();

        // Сохраняет базовый URL для последующего предпросмотра.
        _baseUrl = baseUrl;
        // Сохраняет ссылку на документацию текущего запроса.
        _documentationUrl = documentationUrl;
        // Сохраняет шаблон URL с placeholder-параметрами.
        _urlTemplate = urlTemplate;
        // Материализует path-параметры в коллекцию с поддержкой привязок.
        _urlParams = new ObservableCollection<RequestParam>(urlParams);
        // Материализует query-параметры в коллекцию с поддержкой привязок.
        _queryParams = new ObservableCollection<RequestParam>(queryParams);

        // Устанавливает видимый заголовок диалога.
        TxtTitle.Text = title;
        if (!string.IsNullOrWhiteSpace(_documentationUrl))
        {
            // Показывает кнопку открытия документации, если ссылка передана.
            BtnOpenDocs.Visibility = Visibility.Visible;
            // Отображает саму ссылку во всплывающей подсказке кнопки.
            BtnOpenDocs.ToolTip = _documentationUrl;
        }

        // Настраивает секцию path-параметров.
        if (_urlParams.Count > 0)
        {
            // Привязывает список параметров пути к UI.
            UrlParamsList.ItemsSource = _urlParams;
            // Показывает группу path-параметров.
            GrpUrlParams.Visibility = Visibility.Visible;

            // Подписывается на изменения, чтобы обновлять предпросмотр URL.
            foreach (var p in _urlParams)
                p.PropertyChanged += (_, _) => RefreshUrlPreview();
        }

        // Настраивает секцию query-параметров.
        if (_queryParams.Count > 0)
        {
            // Привязывает список query-параметров к UI.
            QueryParamsList.ItemsSource = _queryParams;
            // Показывает группу query-параметров.
            GrpQueryParams.Visibility = Visibility.Visible;

            // Подписывается на изменения, чтобы обновлять предпросмотр URL.
            foreach (var p in _queryParams)
                p.PropertyChanged += (_, _) => RefreshUrlPreview();
        }

        // Настраивает секцию тела запроса.
        if (defaultBody != null)
        {
            // Заполняет текстовое поле телом запроса по умолчанию.
            TxtBody.Text = defaultBody;
            // Показывает группу редактирования тела запроса.
            GrpBody.Visibility = Visibility.Visible;
        }

        // Вычисляет начальный предпросмотр итогового URL.
        RefreshUrlPreview();
    }

    /// <summary>
    /// Пересчитывает строку предпросмотра итогового URL по текущим параметрам.
    /// </summary>
    private void RefreshUrlPreview()
    {
        // Начинает сборку URL с шаблона пути.
        var path = _urlTemplate;
        foreach (var p in _urlParams)
        {
            if (!string.IsNullOrWhiteSpace(p.Value))
                // Подставляет заполненные path-параметры в шаблон URL.
                path = path.Replace($"{{{p.Name}}}", Uri.EscapeDataString(p.Value));
        }

        // Собирает query string только из непустых параметров.
        var qs = BuildQueryString(_queryParams, includeEmpty: false);
        // Выводит итоговый URL в поле предпросмотра.
        TxtUrlPreview.Text = _baseUrl + path + (string.IsNullOrEmpty(qs) ? "" : "?" + qs);
    }

    /// <summary>
    /// Преобразует набор query-параметров в строку URL.
    /// </summary>
    /// <param name="queryParams">Список query-параметров.</param>
    /// <param name="includeEmpty">Нужно ли включать пустые значения.</param>
    /// <returns>Собранная строка query-параметров без начального вопросительного знака.</returns>
    private static string BuildQueryString(IEnumerable<RequestParam> queryParams, bool includeEmpty)
    {
        // Накапливает итоговую строку query-параметров.
        var sb = new StringBuilder();
        foreach (var p in queryParams)
        {
            if (!includeEmpty && string.IsNullOrWhiteSpace(p.Value))
                continue;
            if (sb.Length > 0) sb.Append('&');
            sb.Append(Uri.EscapeDataString(p.Name));
            sb.Append('=');
            sb.Append(Uri.EscapeDataString(p.Value));
        }
        return sb.ToString();
    }

    /// <summary>
    /// Подтверждает ввод и возвращает итоговые значения в вызывающий код.
    /// </summary>
    /// <param name="sender">Источник события.</param>
    /// <param name="e">Аргументы события.</param>
    private void BtnSend_Click(object sender, RoutedEventArgs e)
    {
        // Сохраняет введённое тело запроса, если секция видима.
        FinalBody = GrpBody.Visibility == Visibility.Visible ? TxtBody.Text : null;
        // Закрывает диалог с положительным результатом.
        DialogResult = true;
        Close();
    }

    /// <summary>
    /// Закрывает диалог без отправки запроса.
    /// </summary>
    /// <param name="sender">Источник события.</param>
    /// <param name="e">Аргументы события.</param>
    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        // Возвращает отрицательный результат вызвавшему окну.
        DialogResult = false;
        Close();
    }

    /// <summary>
    /// Открывает документацию XWiki для текущего запроса во внешнем браузере.
    /// </summary>
    /// <param name="sender">Источник события.</param>
    /// <param name="e">Аргументы события.</param>
    private void BtnOpenDocs_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_documentationUrl))
            return;

        // Открывает ссылку на документацию системным браузером.
        Process.Start(new ProcessStartInfo(_documentationUrl)
        {
            UseShellExecute = true
        });
    }
}
