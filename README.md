# XWiki API Tester

WPF приложение для тестирования XWiki REST API на .NET 10.

## Требования

- .NET 10 SDK
- Доступ к XWiki серверу

## Запуск

```powershell
cd XWikiApiTester
dotnet run
```

## Конфигурация

В верхней части окна настройте параметры подключения:

| Поле | Описание | Значение по умолчанию |
|------|----------|----------------------|
| Wiki URL | Базовый URL XWiki REST API | https://xwiki.gelusoft.com |
| Username | Имя пользователя | guest |
| Password | Пароль | guest123 |
| Wiki | Имя вики | xwiki |
| Space | Пространство | Main |
| Page | Страница | WebHome |
| Attachment | Имя вложения | (опционально) |
| Object | Класс объекта | (опционально) |
| Search Query | Запрос поиска | (опционально) |

### Настройка ИИ (LM Studio / OpenAI-compatible API)

- В поле LM Studio URL указывайте базовый адрес OpenAI-compatible API. Приложение автоматически нормализует его к виду /v1.
- Примеры корректных значений: http://localhost:1234, http://localhost:1234/v1, http://localhost:1234/v1/chat/completions
- Поле Model можно оставить пустым: приложение попробует автоматически взять первую доступную модель через GET /v1/models.
- В Wiki URL указывайте адрес XWiki, а не адрес LM Studio. Это разные поля и разные серверы.

### Окно LM Studio

- Вкладка Общее проверяет доступность LM Studio через GET /v1/models и позволяет выбрать модель в главное окно.
- Вкладка Создание страницы по промту генерирует набор страниц и публикует его в текущее пространство XWiki.
- Вкладка Редактирование по промту читает текущую страницу XWiki, обновляет её через ИИ и сохраняет обратно.
- Вкладка Создание документации читает файлы выбранного проекта локально через код приложения, разбивает их на чанки, отправляет в LM Studio для анализа и публикует итоговую документацию в XWiki.

## Доступные API методы

### Wikis
- **GET /rest/wikis** - Получить список всех вики ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HWikis))

### Spaces
- **GET /rest/wikis/{wiki}/spaces** - Получить список пространств в вики ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HSpaces))

### Pages
- **GET /rest/wikis/{wiki}/spaces/{space}/pages** - Получить список страниц в пространстве ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HPages))
- **GET /rest/wikis/{wiki}/spaces/{space}/pages/{page}** - Получить контент страницы ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HPages))
- **PUT /rest/wikis/{wiki}/spaces/{space}/pages/{page}** - Создать новую страницу ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HPages))
- **PUT /rest/wikis/{wiki}/spaces/{space}/pages/{page}** - Обновить страницу ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HPages))
- **DELETE /rest/wikis/{wiki}/spaces/{space}/pages/{page}** - Удалить страницу ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HPages))

### Objects
- **GET /rest/wikis/{wiki}/spaces/{space}/pages/{page}/objects** - Получить объекты страницы ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HObjects))
- **GET /rest/wikis/{wiki}/spaces/{space}/pages/{page}/objects/{object}** - Получить конкретный объект ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HObjects))
- **POST /rest/wikis/{wiki}/spaces/{space}/pages/{page}/objects** - Создать объект ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HObjects))
- **PUT /rest/wikis/{wiki}/spaces/{space}/pages/{page}/objects/{object}** - Обновить объект ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HObjects))
- **DELETE /rest/wikis/{wiki}/spaces/{space}/pages/{page}/objects/{object}** - Удалить объект ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HObjects))

### Attachments
- **GET /rest/wikis/{wiki}/spaces/{space}/pages/{page}/attachments** - Получить список вложений ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HAttachments))
- **GET /rest/wikis/{wiki}/spaces/{space}/pages/{page}/attachments/{attachment}** - Получить вложение ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HAttachments))
- **PUT /rest/wikis/{wiki}/spaces/{space}/pages/{page}/attachments/{attachment}** - Загрузить вложение ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HAttachments))
- **DELETE /rest/wikis/{wiki}/spaces/{space}/pages/{page}/attachments/{attachment}** - Удалить вложение ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HAttachments))

### Properties
- **GET /rest/wikis/{wiki}/spaces/{space}/pages/{page}/objects/{object}/0/properties** - Получить свойства объекта ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HObjects))
- **GET /rest/wikis/{wiki}/spaces/{space}/pages/{page}/objects/{object}/0/properties/{property}** - Получить конкретное свойство ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HObjects))
- **PUT /rest/wikis/{wiki}/spaces/{space}/pages/{page}/objects/{object}/0/properties/{property}** - Обновить свойство ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HObjects))

### Search
- **GET /rest/wikis/{wiki}/search** - Выполнить поиск (использует поле Search Query) ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HSearch))

### Users
- **GET /rest/wikis/{wiki}/users** - Получить список пользователей ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HUsers))
- **GET /rest/wikis/{wiki}/users/{user}** - Получить информацию о пользователе ([Документация](https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI#HUsers))

## Как использовать

1. Настройте параметры подключения в верхней части окна
2. Нажмите на кнопку соответствующего API метода
3. Результат отобразится в секции "Response"
4. Предпросмотр запроса доступен в секции "Request Preview"

## Примечания

- Аутентификация происходит автоматически при первом запросе через Basic Authentication
- Для примера xwiki.gelusoft.com используйте корневой URL сайта, без суффикса /xwiki
- Для LM Studio используется OpenAI-compatible API: POST /v1/chat/completions и GET /v1/models
- Все JSON ответы форматируются для удобного чтения
- Для создания/обновления страниц и объектов используются предустановленные тестовые данные
- Вы можете модифицировать код в `MainWindow.xaml.cs` для кастомизации тестовых данных

## Документация XWiki REST API

Официальная документация: https://www.xwiki.org/xwiki/bin/view/Documentation/UserGuide/Features/XWikiRESTfulAPI/
