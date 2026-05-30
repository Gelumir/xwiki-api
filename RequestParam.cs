using System.ComponentModel;

namespace XWikiApiTester;

/// <summary>
/// Описывает один параметр REST-запроса для редактирования в UI.
/// </summary>
public class RequestParam : INotifyPropertyChanged
{
    // Хранит текущее значение параметра.
    private string _value = "";

    // Содержит имя параметра в URL или query string.
    public string Name { get; init; } = "";

    // Содержит человекочитаемое описание параметра.
    public string Description { get; init; } = "";

    // Содержит список предлагаемых значений для выпадающего списка.
    public List<string> PossibleValues { get; init; } = [];

    /// <summary>
    /// Возвращает и обновляет текущее значение параметра.
    /// </summary>
    public string Value
    {
        get => _value;
        set
        {
            if (_value != value)
            {
                // Обновляет внутреннее значение параметра.
                _value = value;
                // Уведомляет привязки UI о смене значения.
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            }
        }
    }

    /// <summary>
    /// Событие изменения свойства для WPF-привязок.
    /// </summary>
    public event PropertyChangedEventHandler? PropertyChanged;
}
