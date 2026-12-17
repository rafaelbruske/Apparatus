using Apparatus.Core.Notch;
using Xunit;

namespace Apparatus.Core.Tests;

public sealed class NotchNotebookTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "apparatus-notebook-" + Guid.NewGuid().ToString("N"));

    private string File_ => Path.Combine(_folder, "notch-notes.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void StartsEmpty_AndWritesNothingUntilThereIsSomething()
    {
        var book = new NotchNotebook(File_);

        Assert.Equal("", book.Note);
        Assert.Empty(book.Tasks);
        Assert.True(book.Save());
        Assert.False(File.Exists(File_));
    }

    [Fact]
    public void Note_IsKeptOnlyAfterSave()
    {
        var book = new NotchNotebook(File_);
        book.SetNote("comprar café\r\nligar para o banco");

        Assert.False(File.Exists(File_));
        Assert.True(book.Save());

        Assert.Equal("comprar café\r\nligar para o banco", new NotchNotebook(File_).Note);
    }

    [Fact]
    public void Note_IsCutAtTheLimit()
    {
        var book = new NotchNotebook(File_);
        book.SetNote(new string('a', NotchNotebook.MaxNoteLength + 10));

        Assert.Equal(NotchNotebook.MaxNoteLength, book.Note.Length);
    }

    [Fact]
    public void Tasks_AreSavedAtEachChange()
    {
        var book = new NotchNotebook(File_);
        Assert.True(book.AddTask("  revisar o relatório  "));
        Assert.True(book.AddTask("enviar"));
        book.Toggle(book.Tasks[0]);

        var again = new NotchNotebook(File_);
        Assert.Equal(new[] { "revisar o relatório", "enviar" }, again.Tasks.Select(t => t.Text));
        Assert.Equal(new[] { true, false }, again.Tasks.Select(t => t.Done));

        Assert.Equal(1, again.ClearDone());
        again.Remove(again.Tasks[0]);
        Assert.Empty(new NotchNotebook(File_).Tasks);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Tasks_EmptyTextIsRefused(string? text)
    {
        var book = new NotchNotebook(File_);

        Assert.False(book.AddTask(text));
        Assert.Empty(book.Tasks);
    }

    [Fact]
    public void Tasks_AreLimitedInNumberAndLength()
    {
        var book = new NotchNotebook(File_);
        for (int i = 0; i < NotchNotebook.MaxTasks; i++) Assert.True(book.AddTask(new string('x', NotchNotebook.MaxTaskLength + 5)));

        Assert.False(book.AddTask("mais uma"));
        Assert.Equal(NotchNotebook.MaxTasks, book.Tasks.Count);
        Assert.Equal(NotchNotebook.MaxTaskLength, book.Tasks[0].Text.Length);
    }

    [Fact]
    public void ADamagedFileIsCopiedAsideBeforeBeingReplaced()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(File_, "{ not json");

        var book = new NotchNotebook(File_);
        book.AddTask("nova");

        Assert.Equal("{ not json", File.ReadAllText(File_ + ".broken"));
        Assert.Single(new NotchNotebook(File_).Tasks);
    }

    [Fact]
    public void AFileThatCannotBeReadIsNeverWrittenOver()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(File_, "{\"Note\":\"importante\"}");
        NotchNotebook book;
        using (new FileStream(File_, FileMode.Open, FileAccess.Read, FileShare.None)) book = new NotchNotebook(File_);

        book.SetNote("outra");

        Assert.False(book.Save());
        Assert.Contains("importante", File.ReadAllText(File_));
    }
}
