using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;

namespace Hive;

public sealed class HiveLocalization : INotifyPropertyChanged
{
    public static HiveLocalization Instance { get; } = new();
    public string Language { get; private set; } = "en";
    public CultureInfo Culture => CultureInfo.GetCultureInfo(Language == "ru" ? "ru-RU" : "en-US");

    private static readonly Dictionary<string, string> Russian = new()
    {
        ["Settings"] = "Настройки",
        ["Home"] = "Главная",
        ["Choose a Hive workspace"] = "Выберите рабочую область Hive",
        ["General"] = "Общие",
        ["Language"] = "Язык",
        ["Export logs"] = "Экспорт журналов",
        ["Export latest log"] = "Экспортировать последний журнал",
        ["Workspace"] = "Рабочая область",
        ["Choose workspace"] = "Выбрать рабочую область",
        ["MCP"] = "MCP",
        ["Request timeout"] = "Тайм-аут запроса",
        ["Maximum response size"] = "Максимальный размер ответа",
        ["Seconds"] = "сек.",
        ["KiB"] = "КиБ",
        ["Add new note"] = "Добавить заметку",
        ["Note actions"] = "Действия с заметкой",
        ["Rename"] = "Переименовать",
        ["Rename note"] = "Переименовать заметку",
        ["Note title"] = "Название заметки",
        ["Delete"] = "Удалить",
        ["Delete note"] = "Удалить заметку",
        ["Cancel"] = "Отмена",
        ["Save"] = "Сохранить",
        ["Move to trash"] = "Переместить в корзину",
        ["Files are kept in .hive/trash."] = "Файлы сохраняются в .hive/trash.",
        ["Move “{0}” to the workspace trash?"] = "Переместить «{0}» в корзину рабочей области?",
        ["Note moved to trash."] = "Заметка перемещена в корзину.",
        ["Could not move the note to trash."] = "Не удалось переместить заметку в корзину.",
        ["Add a note or connect an AI agent using MCP."] = "Добавьте заметку или подключите ИИ-агента через MCP.",
        ["Choose a workspace folder to save notes."] = "Выберите папку рабочей области для заметок.",
        ["Untitled note"] = "Заметка без названия",
        ["Created"] = "Создано",
        ["Edited"] = "Изменено",
        ["Created by"] = "Автор",
        ["User"] = "Пользователь",
        ["AI agent"] = "ИИ-агент",
        ["Unknown"] = "Неизвестен",
        ["Tokens"] = "Токены",
        ["Minimize"] = "Свернуть",
        ["Close"] = "Закрыть",
        ["Connect an AI agent"] = "Подключить ИИ-агента",
        ["Add this configuration to your agent. The agent starts Hive's local MCP server when it connects."] = "Добавьте конфигурацию в настройки агента. При подключении он запустит локальный MCP-сервер Hive.",
        ["The agent uses the workspace currently selected in Hive."] = "Агент использует выбранную в Hive рабочую область.",
        ["Choose a workspace in Hive before using the tools."] = "Перед использованием инструментов выберите рабочую область в Hive.",
        ["Agent configuration"] = "Конфигурация агента",
        ["hive_read lists or reads notes. hive_publish creates a new note."] = "hive_read показывает или читает заметки. hive_publish создаёт новую заметку.",
        ["Copy configuration"] = "Скопировать конфигурацию",
        ["Done"] = "Готово",
        ["Copied."] = "Скопировано.",
        ["Could not copy. Select the text to copy it manually."] = "Не удалось скопировать. Выделите текст и скопируйте его вручную.",
        ["Unsaved notes"] = "Несохранённые заметки",
        ["Some notes could not be saved. Close anyway?"] = "Некоторые заметки не удалось сохранить. Всё равно закрыть?",
        ["Keep open"] = "Оставить открытым",
        ["Close anyway"] = "Всё равно закрыть",
        ["The editor could not start."] = "Не удалось запустить редактор.",
        ["The workspace configuration could not be read."] = "Не удалось прочитать конфигурацию рабочей области.",
        ["Folder selection is unavailable on this device."] = "Выбор папки недоступен на этом устройстве.",
        ["Choose a folder on this device."] = "Выберите папку на этом устройстве.",
        ["Could not choose a workspace folder."] = "Не удалось выбрать папку рабочей области.",
        ["Workspace opened, but its location could not be saved."] = "Рабочая область открыта, но её путь не удалось сохранить.",
        ["Previous notes could not be imported. Their original file is unchanged."] = "Не удалось импортировать старые заметки. Исходный файл не изменён.",
        ["Could not open the workspace folder."] = "Не удалось открыть рабочую область.",
        ["The selected note could not be opened in the editor."] = "Не удалось открыть заметку в редакторе.",
        ["Could not create a note in this workspace."] = "Не удалось создать заметку в рабочей области.",
        ["Note renamed, but its edit date could not be updated."] = "Заметка переименована, но дату изменения обновить не удалось.",
        ["Note renamed, but its metadata could not be updated."] = "Заметка переименована, но метаданные обновить не удалось.",
        ["Could not rename the note. Its previous file is still available."] = "Не удалось переименовать заметку. Исходный файл сохранён.",
        ["Could not save a note. Your changes are still open."] = "Не удалось сохранить заметку. Изменения остаются открытыми.",
        ["Live workspace updates are unavailable for this folder."] = "Автообновление недоступно для этой папки.",
        ["Could not refresh the workspace folder."] = "Не удалось обновить рабочую область.",
        ["Settings could not be saved."] = "Не удалось сохранить настройки.",
        ["Log exported."] = "Журнал экспортирован.",
        ["No log is available."] = "Журнал отсутствует.",
        ["Could not export the log."] = "Не удалось экспортировать журнал."
    };

    public static string Get(string english) => Instance.Language == "ru" && Russian.TryGetValue(english, out var value) ? value : english;

    public void SetLanguage(string? language)
    {
        var next = language == "ru" ? "ru" : "en";
        if (Language == next) return;
        Language = next;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
    }

    public string Settings => Get("Settings");
    public string Home => Get("Home");
    public string UntitledNote => Get("Untitled note");
    public string General => Get("General");
    public string SettingsMcp => Get("MCP");
    public string LanguageLabel => Get("Language");
    public string ExportLogs => Get("Export logs");
    public string ExportLatestLog => Get("Export latest log");
    public string Workspace => Get("Workspace");
    public string ChooseWorkspace => Get("Choose workspace");
    public string RequestTimeout => Get("Request timeout");
    public string MaximumResponseSize => Get("Maximum response size");
    public string Seconds => Get("Seconds");
    public string KiB => Get("KiB");
    public string AddNewNote => Get("Add new note");
    public string EmptyWorkspace => Get("Add a note or connect an AI agent using MCP.");
    public string ChooseWorkspacePrompt => Get("Choose a workspace folder to save notes.");
    public string Minimize => Get("Minimize");
    public string Close => Get("Close");
    public string ConnectAgent => Get("Connect an AI agent");
    public string AgentInstructions => Get("Add this configuration to your agent. The agent starts Hive's local MCP server when it connects.");
    public string WorkspaceHint => Get("The agent uses the workspace currently selected in Hive.");
    public string NoWorkspaceHint => Get("Choose a workspace in Hive before using the tools.");
    public string AgentConfiguration => Get("Agent configuration");
    public string ToolDescription => Get("hive_read lists or reads notes. hive_publish creates a new note.");
    public string CopyConfiguration => Get("Copy configuration");
    public string Done => Get("Done");

    public event PropertyChangedEventHandler? PropertyChanged;
}
