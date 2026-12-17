using System.Text.Json;

namespace Apparatus.Core.Notch;

/// <summary>A line of the task card.</summary>
public sealed class NotchTask
{
    public string Text { get; set; } = "";
    public bool Done { get; set; }
}

/// <summary>
/// The quick note and the task list of the notch: one of each, shown by every note or task card. Kept in a file of their own, not in the
/// settings: they are written while the user types, and a settings change rebuilds the panel under their hands.
/// </summary>
public sealed class NotchNotebook
{
    public const int MaxNoteLength = 4000;
    public const int MaxTasks = 50;
    public const int MaxTaskLength = 200;

    private sealed class Content
    {
        public string Note { get; set; } = "";
        public List<NotchTask> Tasks { get; set; } = new();
    }

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    private readonly string _path;
    private readonly Content _content;
    private bool _dirty;
    private bool _unreadable;

    public NotchNotebook(string path)
    {
        _path = path;
        _content = Load();
    }

    public string Note => _content.Note;

    /// <summary>The tasks in the order they were added.</summary>
    public IReadOnlyList<NotchTask> Tasks => _content.Tasks;

    /// <summary>Changes the note in memory; <see cref="Save"/> writes it, so that typing does not write the file at every key.</summary>
    public void SetNote(string? text)
    {
        text ??= "";
        if (text.Length > MaxNoteLength) text = text[..MaxNoteLength];
        if (text == _content.Note) return;
        _content.Note = text;
        _dirty = true;
    }

    /// <summary>Adds a task and saves. False for an empty text or a full list.</summary>
    public bool AddTask(string? text)
    {
        text = (text ?? "").Trim();
        if (text.Length == 0 || _content.Tasks.Count >= MaxTasks) return false;
        if (text.Length > MaxTaskLength) text = text[..MaxTaskLength];
        _content.Tasks.Add(new NotchTask { Text = text });
        Changed();
        return true;
    }

    public void Toggle(NotchTask task)
    {
        if (!_content.Tasks.Contains(task)) return;
        task.Done = !task.Done;
        Changed();
    }

    public void Remove(NotchTask task)
    {
        if (_content.Tasks.Remove(task)) Changed();
    }

    /// <summary>Removes the tasks already done. Returns how many.</summary>
    public int ClearDone()
    {
        int removed = _content.Tasks.RemoveAll(t => t.Done);
        if (removed > 0) Changed();
        return removed;
    }

    /// <summary>Writes the file when something changed since it was last written. False when it could not be written.</summary>
    public bool Save()
    {
        if (!_dirty) return true;
        if (_unreadable) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
            var temporary = _path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(_content, Json));
            File.Move(temporary, _path, overwrite: true);
            _dirty = false;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            AppLog.Warn($"Notch: saving the notes failed: {ex.Message}");
            return false;
        }
    }

    private void Changed()
    {
        _dirty = true;
        Save();
    }

    private Content Load()
    {
        try
        {
            if (!File.Exists(_path)) return new Content();
            var read = JsonSerializer.Deserialize<Content>(File.ReadAllText(_path), Json) ?? new Content();
            read.Note ??= "";
            read.Tasks = (read.Tasks ?? new()).Where(t => !string.IsNullOrWhiteSpace(t?.Text)).ToList();
            return read;
        }
        catch (JsonException ex)
        {
            // Damaged: keep a copy of what is there before anything is written over it.
            AppLog.Warn($"Notch: the notes file is damaged: {ex.Message}");
            try { File.Copy(_path, _path + ".broken", overwrite: true); }
            catch (Exception copy) when (copy is IOException or UnauthorizedAccessException) { _unreadable = true; }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Locked or out of reach, not damaged: show nothing and never write over it.
            AppLog.Warn($"Notch: reading the notes failed: {ex.Message}");
            _unreadable = true;
        }
        return new Content();
    }
}
