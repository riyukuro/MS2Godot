using Ms2.Net.Packets;

namespace Ms2.Ui.Skills;

/// <summary>
/// The local player's job system for those who only ask it something (PC::GetJobSystem, one object in the client): read once for a book,
/// not at every question. A refresh of the game menu alone asks three times. Who changes a job system or keeps one while the book
/// changes reads its own.
/// </summary>
public sealed class BookJobs
{
    JobSystem jobs;
    UiModel model;
    SkillTables tables;
    SkillBook book;

    /// <summary>The job system of <paramref name="book"/> (null: none came yet, no job). The book is one packet's and never changes.</summary>
    public JobSystem Of(UiModel model, SkillBook book)
    {
        var tables = model.Tables.Skills;
        if (jobs != null && this.model == model && this.tables == tables && this.book == book) return jobs;
        var read = new JobSystem(tables) { IsFeatureEnabled = model.IsFeatureEnabled };
        if (book != null) read.Read(book);
        (jobs, this.model, this.tables, this.book) = (read, model, tables, book);
        return read;
    }
}
