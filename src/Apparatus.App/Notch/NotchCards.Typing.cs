using Apparatus.Core.Notch;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Apparatus.App;

/// <summary>A card with a text box: the panel takes the focus while the user types in it, and gives it back with Esc.</summary>
public abstract class TypingCardView : NotchCardView
{
    protected TypingCardView(NotchService owner, NotchCard card) : base(owner, card) { }

    /// <summary>A small text box that asks the panel for the focus when clicked.</summary>
    protected TextBox Box(string placeholder)
    {
        var box = new TextBox { PlaceholderText = placeholder, FontSize = 12, MinHeight = 0, MinWidth = 0, Padding = new Thickness(8, 4, 6, 4) };
        box.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((_, _) => Owner.BeginTyping(box)), handledEventsToo: true);
        box.KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Escape) return;
            e.Handled = true;
            Owner.EndTyping();
        };
        return box;
    }

    /// <summary>The wheel over a card that scrolls must not turn the page when its list reaches an end.</summary>
    protected static void KeepWheel(FrameworkElement element) =>
        element.AddHandler(UIElement.PointerWheelChangedEvent, new PointerEventHandler((_, e) => e.Handled = true), handledEventsToo: true);

    protected static Grid Rows(UIElement top, UIElement middle, UIElement? bottom = null)
    {
        var grid = new Grid { RowSpacing = 4 };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(top);
        Grid.SetRow((FrameworkElement)middle, 1);
        grid.Children.Add(middle);
        if (bottom is not null)
        {
            Grid.SetRow((FrameworkElement)bottom, 2);
            grid.Children.Add(bottom);
        }
        return grid;
    }
}

// ============================================================================ quick note

public sealed class NotesCardView : TypingCardView
{
    private readonly TextBox _box;

    public NotesCardView(NotchService owner, NotchCard card) : base(owner, card)
    {
        _box = Box("Escreva aqui");
        _box.AcceptsReturn = true;
        _box.TextWrapping = TextWrapping.Wrap;
        _box.MaxLength = NotchNotebook.MaxNoteLength;
        _box.Text = owner.Notebook.Note;
        _box.TextChanged += (_, _) =>
        {
            Owner.Notebook.SetNote(_box.Text);
            Owner.NoteChanged();
        };
        ScrollViewer.SetVerticalScrollBarVisibility(_box, ScrollBarVisibility.Auto);
        Element = Shell(Rows(Text("Nota rápida", 11, opacity: 0.7), _box), new Thickness(8, 6, 8, 8));
        KeepWheel(Element);
        Hint(Element, "Nota rápida", "Clique no texto para escrever; Esc devolve o teclado ao programa anterior.");
    }

    public override Task RefreshAsync()
    {
        // Another note card (on another page) may have changed it.
        if (!Owner.IsTypingIn(_box) && _box.Text != Owner.Notebook.Note) _box.Text = Owner.Notebook.Note;
        return Task.CompletedTask;
    }
}

// ============================================================================ tasks

public sealed class TasksCardView : TypingCardView
{
    private readonly StackPanel _list = new() { Spacing = 1 };
    private readonly Button _clear;
    private string? _shownList;

    public TasksCardView(NotchService owner, NotchCard card) : base(owner, card)
    {
        _clear = IconButton("\uE74D", () => { Owner.Notebook.ClearDone(); Show(); }, "Limpar concluídas", "Apaga as tarefas já marcadas.", 22, 11);
        _clear.HorizontalAlignment = HorizontalAlignment.Right;
        _clear.Margin = new Thickness(0, -3, 0, -3);
        var header = new Grid();
        header.Children.Add(Text("Tarefas", 11, opacity: 0.7));
        header.Children.Add(_clear);

        var entry = Box("Nova tarefa");
        entry.MaxLength = NotchNotebook.MaxTaskLength;
        Hint(entry, "Nova tarefa", "Escreva e tecle Enter; Esc devolve o teclado.");
        entry.KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Enter) return;
            e.Handled = true;
            if (Owner.Notebook.AddTask(entry.Text))
            {
                entry.Text = "";
                Show();
            }
            else if (entry.Text.Trim().Length > 0) Owner.ShowHint("Lista cheia", "Apague uma tarefa antes de criar outra.");
        };

        var scroll = new ScrollViewer { Content = _list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Element = Shell(Rows(header, scroll, entry), new Thickness(8, 6, 8, 8));
        KeepWheel(Element);
        Hint(Element, "Tarefas", "Uma lista rápida: marque o que fez e acrescente embaixo.");
        Show();
    }

    public override Task RefreshAsync()
    {
        Show();
        return Task.CompletedTask;
    }

    /// <summary>Draws the list again when it changed: what is pending first, what is done struck through after it.</summary>
    private void Show()
    {
        var tasks = Owner.Notebook.Tasks.OrderBy(t => t.Done).ToList();
        string key = string.Join("\n", tasks.Select(t => (t.Done ? "x" : " ") + t.Text));
        if (key == _shownList) return;
        _shownList = key;

        _clear.Visibility = tasks.Any(t => t.Done) ? Visibility.Visible : Visibility.Collapsed;
        _list.Children.Clear();
        if (tasks.Count == 0) _list.Children.Add(Text("Nada pendente", 12, opacity: 0.6));
        foreach (var task in tasks) _list.Children.Add(Row(task));
    }

    private UIElement Row(NotchTask task)
    {
        var text = Text(task.Text, 12, opacity: task.Done ? 0.5 : 1);
        if (task.Done) text.TextDecorations = Windows.UI.Text.TextDecorations.Strikethrough;
        var mark = Icon(task.Done ? "\uE73A" : "\uE739", 12);
        var content = new Grid { ColumnSpacing = 6 };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        content.Children.Add(mark);
        Grid.SetColumn(text, 1);
        content.Children.Add(text);

        var toggle = Flat(content, () => { Owner.Notebook.Toggle(task); Show(); });
        toggle.HorizontalAlignment = HorizontalAlignment.Stretch;
        toggle.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        toggle.Padding = new Thickness(2, 0, 2, 0);
        Hint(toggle, task.Done ? "Desmarcar" : "Concluir tarefa", task.Text);

        var remove = IconButton("\uE711", () => { Owner.Notebook.Remove(task); Show(); }, "Apagar", "Tira a tarefa da lista.", 20, 8);
        remove.Opacity = 0.6;

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(toggle);
        Grid.SetColumn(remove, 1);
        row.Children.Add(remove);
        return row;
    }

    private static Button Flat(UIElement content, Action click)
    {
        var b = new Button
        {
            Content = content, Height = 22, MinHeight = 0, MinWidth = 0, BorderThickness = new Thickness(0),
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Transparent), IsTabStop = false, AllowFocusOnInteraction = false,
        };
        b.Click += (_, _) => click();
        return b;
    }
}
