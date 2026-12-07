namespace Ms2.Ui;

/// <summary>
/// The own character's level and job group as an NPC talk reads them (the quest rewards and requirements, the complete talk's reward
/// items FUN_140748050): a live session's user block (User.JobCode holds the job group id, 1/10..110), the offline stub without a session.
/// A session whose user block has not arrived yet keeps the stub's level and a job group of 0.
/// </summary>
public static class TalkPlayerStats
{
    /// <summary>(Level, JobGroup).</summary>
    public static (int Level, int JobGroup) Resolve(bool hasLive, int? liveLevel, int? liveJobGroup, int stubLevel, int stubJobGroup) =>
        hasLive ? (liveLevel ?? stubLevel, liveJobGroup ?? 0) : (stubLevel, stubJobGroup);
}
