namespace NOXdock.App.ViewModels;

/// <summary>
/// Represents a file held in the NOXdock File Tray.
/// </summary>
public sealed record TrayFileItem(string FileName, string FullPath, string SizeDisplay);

/// <summary>
/// Represents a captured clipboard history entry.
/// </summary>
public sealed record ClipItem(string Kind, string PreviewText, string FullText, string AgeLabel);

/// <summary>
/// Represents an interactive checklist item parsed from the NOXdock scratchpad note.
/// </summary>
public sealed record NoteChecklistItem(int LineIndex, string Text, bool IsChecked);

/// <summary>
/// Represents a scheduled event on the NOXdock Agenda timeline.
/// </summary>
public sealed record AgendaEventItem(string TimeLabel, string Title);
