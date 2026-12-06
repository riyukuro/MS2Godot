using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>UISurveyDialog's packet handling (uisurveydialog.cpp): the chat lines, the open and close rules, the vote.</summary>
public class SurveyTests
{
    sealed class Rig
    {
        public readonly List<string> Lines = new();
        public readonly List<IOutPacket> Sent = new();
        public bool Open; public int Opens, Closes;
        public SurveyState State;
        public Rig(long own = 5)
        {
            State = new SurveyState
            {
                Common = id => id switch
                {
                    0xc8d => "Named", 0xc8e => "Anon", 0xc8f => "None", 0xc90 => "Sc90", 0xc92 => "Sc92",
                    0xc91 or 0xc93 or 0xc97 or 0xc99 => $"S{id:x}:{{0}}|{{1}}",
                    0xc95 or 0xc96 => $"S{id:x}:{{0}}|{{1}}|{{2}}",
                    0xc98 => "Sc98:{0}",
                    0xc9a => "Sc9a:{0}|{1}",
                    _ => $"S{id:x}",
                },
                Chat = (t, k) => Lines.Add($"{k:x}:{t}"),
                OwnCharacterId = () => own,
                IsOpen = () => Open,
                Open = () => { Open = true; Opens++; },
                Close = () => { Open = false; Closes++; },
                Send = Sent.Add,
            };
        }
    }

    [Test]
    public void TheListingPrintsTheTitleTheAnswersAndTheEnd()
    {
        var r = new Rig();
        r.State.OnPacket(new SurveyListing("Q", true, new List<string> { "a", "b" }));
        Assert.That(r.Lines, Is.EqualTo(new[] { "14:Sc91:Named|Q", "14:- a", "14:- b", "14:Sc92" }));
    }

    [Test]
    public void TheNoSurveyAndTheAnsweredLines()
    {
        var r = new Rig();
        r.State.OnPacket(new SurveyNone());
        r.State.OnPacket(new SurveyAnswered("N"));
        Assert.That(r.Lines, Is.EqualTo(new[] { "14:Sc90", "14:Sc98:N" }));
    }

    [Test]
    public void TheChangedLinePicksItsStringByTheSecondFlag()
    {
        var r = new Rig();
        r.State.OnPacket(new SurveyChanged("A", false, "B", true));
        r.State.OnPacket(new SurveyChanged("A", true, "B", false));
        Assert.That(r.Lines, Is.EqualTo(new[] { "14:Sc95:Anon|A|B", "14:Sc96:Named|A|B" }));
    }

    [Test]
    public void AStartedSurveyIsKeptAndOpensTheWindowAndOnlyTheOwnerSeesTheLine()
    {
        var r = new Rig(own: 5);
        r.State.OnPacket(new SurveyStarted(6, 10, true, "Which?", new List<string> { "x", "y" }));
        Assert.That((r.State.Owner, r.State.Id, r.State.Text, r.State.Answers), Is.EqualTo((6L, 10L, "Which?", new List<string> { "x", "y" })));
        Assert.That((r.Opens, r.Closes, r.Lines), Is.EqualTo((1, 0, new List<string>())));
        Assert.That(r.State.Title, Is.EqualTo("[Named] Which?"));
        r.State.OnPacket(new SurveyStarted(5, 11, false, "Own?", new List<string> { "z" }));
        Assert.That((r.Opens, r.Closes), Is.EqualTo((2, 1)), "an open window closes before it opens again");
        Assert.That(r.Lines, Is.EqualTo(new[] { "14:Sc97:Anon|Own?" }));
        Assert.That(r.State.Answers, Is.EqualTo(new[] { "z" }), "the answers are replaced");
    }

    [Test]
    public void AResultPrintsItsRowsAndClosesTheWindowOfTheSameSurvey()
    {
        var r = new Rig();
        r.State.OnPacket(new SurveyStarted(6, 10, true, "Q", new List<string> { "x" }));
        var rows = new List<SurveyResultRow> { new("x", 2, new List<string> { "v1", "v2" }), new(null, 0, new List<string>()), };
        r.State.OnPacket(new SurveyResult(99, true, "Q", rows));
        Assert.That(r.Open, Is.True, "another survey's result leaves the window");
        Assert.That(r.Lines, Is.EqualTo(new[] { "14:Sc99:Named|Q", "14:Sc9a:x|2 v1 v2" }), "the no answer row with no votes is skipped");
        r.Lines.Clear();
        rows.Insert(1, new SurveyResultRow(null, 1, new List<string> { "v3" }));
        rows.RemoveAt(2);
        r.State.OnPacket(new SurveyResult(10, false, "Q", rows));
        Assert.That(r.Open, Is.False);
        Assert.That(r.Lines, Is.EqualTo(new[] { "14:Sc99:Anon|Q", "14:Sc9a:x|2", "14:Sc9a:None|1" }), "an anonymous result has no names");
    }

    [Test]
    public void AVoteSendsTheIdsAndTheAnswerAndCloses()
    {
        var r = new Rig();
        r.State.OnPacket(new SurveyStarted(6, 10, true, "Q", new List<string> { "x", "y" }));
        r.State.Vote(1);
        Assert.That(r.Sent, Is.EqualTo(new IOutPacket[] { new SurveyVote(6, 10, 1) }));
        Assert.That(r.Open, Is.False);
    }

    [TestCase("2", 2)] [TestCase("-1", -1)] [TestCase(" 7x", 7)] [TestCase("x", 0)] [TestCase("", 0)] [TestCase(null, 0)] [TestCase("+3", 3)]
    public void AtoiReadsTheLeadingNumber(string s, int n) => Assert.That(SurveyDialogController.Atoi(s), Is.EqualTo(n));
}
