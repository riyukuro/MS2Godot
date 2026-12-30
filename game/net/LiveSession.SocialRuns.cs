#if MS2_TESTHOOKS
using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot.Net;

/// <summary>
/// The live run's social steps (MS2_LIVE_COMBAT_STEP) for a two-client proof of the party, club, mail and mentoring windows: each
/// step drives the window through its movie's own callbacks or buttons and logs the book the server's answer filled, so the two
/// clients' logs can be read side by side with the server's.
/// </summary>
public partial class LiveSession
{
    /// <summary>One party, club, mail or mentoring step; false when the step is not one of them.</summary>
    internal async Task<bool> SocialStep(string step, Ui.HudScene hud, Func<int, Task> frames, Func<Func<bool>, int, Task> until,
        Action<string> shot, Action<string, bool> check)
    {
        string[] a = step.Split(':');
        string Arg(int i) => a.Length > i ? a[i] : "";
        bool BoxUp() => MessageBoxLayer.Instance?.Shown == true;
        string Box() => BoxUp() ? $"box \"{MessageBoxLayer.Instance.Controller?.CurrentBox?.Msg?.Replace('\n', ' ')}\"" : "no box";
        switch (a[0])
        {
            case "boxwait":      // boxwait:<s>: a message box shown within s seconds
            {
                int secs = int.TryParse(Arg(1), out int s) ? s : 60;
                await until(BoxUp, 60 * secs);
                GD.Print($"live: social {step}: {Box()}");
                check("a message box is shown", BoxUp());
                return true;
            }
            case "boxanswer":    // boxanswer:<n>[:<text>]: the shown box (waited for up to 3 min) gets the text typed, a shot, then its button n
            {
                await until(BoxUp, 60 * 180);
                bool up = BoxUp();
                GD.Print($"live: social {step}: {Box()}");
                if (up)
                {
                    if (a.Length > 2) MessageBoxLayer.Instance.Type(string.Join(':', a[2..]));
                    await frames(30);
                    shot($"box_{Sanitize(step)}.png");
                    MessageBoxLayer.Instance.Click(int.TryParse(Arg(1), out int n) ? n : 0);
                }
                check($"the box of {step} was there to answer", up);
                await frames(120);
                return true;
            }
            case "partylog":     // the party book: members, leader, hp, field, online
                GD.Print("live: social party: " + PartyLine());
                return true;
            case "partyhas":     // partyhas:<n>[:<s>]: the party book holds n members within s seconds (default 60)
            {
                int want = int.TryParse(Arg(1), out int w) ? w : 2;
                int secs = int.TryParse(Arg(2), out int sw) ? sw : 60;
                await until(() => Party.Members.Count == want || (want <= 1 && !Party.IsInParty), 60 * secs);
                GD.Print($"live: social {step}: {PartyLine()}");
                check($"the party holds {want}", want <= 1 ? !Party.IsInParty : Party.Members.Count == want);
                return true;
            }
            case "partymenu":    // partymenu:<name|me>:<item id>: the party window's slot menu of that member, the item picked (200 leave, 0xca kick, 0xcb leader, 0xcc vote kick, 0xcd ready check)
            {
                bool win = hud.OpenPartyScripted();
                await frames(30);
                long id = Arg(1) == "me" ? CharacterId : Party.Members.FirstOrDefault(m => m.User.Name == Arg(1))?.CharacterId ?? 0;
                bool menu = hud.PartySlotMenuOpen(id);
                await frames(20);
                shot($"party_menu_{Sanitize(Arg(2))}.png");
                int item = Arg(2).StartsWith("0x") ? Convert.ToInt32(Arg(2)[2..], 16) : int.TryParse(Arg(2), out int it) ? it : 0;
                bool picked = menu && hud.PartySlotMenuPick(item);
                await frames(60 * 3);
                GD.Print($"live: social {step}: window {win}, menu {menu}, picked {picked}, {Box()}, {PartyLine()}");
                check($"the party menu item {Arg(2)} for {Arg(1)} was picked", picked);
                return true;
            }
            case "partyshot":    // partyshot:<name>: the party window opened and shot
            {
                bool win = hud.OpenPartyScripted();
                await frames(60);
                shot($"party_{Sanitize(Arg(1))}.png");
                GD.Print($"live: social {step}: window {win}, {PartyLine()}");
                return true;
            }
            case "partylead":    // partylead:<name|me>[:<s>]: the party book's leader is that member within s seconds (default 90)
            {
                long id = Arg(1) == "me" ? CharacterId : 0;
                int secs = int.TryParse(Arg(2), out int s) ? s : 90;
                bool Is() => id != 0 ? Party.LeaderId == id : Party.Members.Any(m => m.Leader && m.User.Name == Arg(1));
                await until(Is, 60 * secs);
                GD.Print($"live: social {step}: {PartyLine()}");
                check($"the party leader is {Arg(1)}", Is());
                return true;
            }
            case "clubcreate":   // clubcreate:<name>: the clubs of earlier runs left, then the party window's create button, the name typed and OK; the staged club waited for
            {
                foreach (var left in Clubs.Clubs.ToList()) GD.Print($"live: social clubcreate: withdraw from the earlier club {left.Id}: {Clubs.Withdraw(left.Id)}");
                await until(() => !Clubs.Clubs.Any(), 60 * 20);
                bool clicked = hud.PartyCreateClubScripted();
                await until(BoxUp, 60 * 5);
                bool up = BoxUp();
                GD.Print($"live: social {step}: clicked {clicked}, {Box()}");
                if (up)
                {
                    MessageBoxLayer.Instance.Type(Arg(1));
                    await frames(30);
                    shot("club_create_box.png");
                    MessageBoxLayer.Instance.Click(0);
                }
                await until(() => Clubs.Clubs.Any(c => c.State == 2), 60 * 60);
                GD.Print($"live: social {step} after: {ClubLine()}");
                check("the club was made", Clubs.Clubs.Any(c => c.State == 2 && c.Name == Arg(1)));
                return true;
            }
            case "clubopen":     // the club window opened as its menu does, the first club selected; the book and a shot
            {
                var c = hud.ClubScripted(true);
                await frames(90);
                if (c != null && Clubs.Clubs.FirstOrDefault() is { } first) c.OnCallback("onSelectCategory", new object[] { 0, first.Id.ToString() });
                await frames(30);
                GD.Print($"live: social clubopen: open {c != null}, {ClubLine()}");
                shot("club_open.png");
                check("the club window opens", c != null);
                return true;
            }
            case "clubcb":       // clubcb:<callback>[:<text>]: the club window's callback (onAddMember, onNameChange, onSettingBuff, onWithdrawal), its box answered OK with the text
            {
                var c = hud.ClubScripted(true);
                await frames(60);
                if (c != null && Clubs.Clubs.FirstOrDefault() is { } first) c.OnCallback("onSelectCategory", new object[] { 0, first.Id.ToString() });
                c?.OnCallback(Arg(1), Array.Empty<object>());
                await until(BoxUp, 60 * 5);
                bool up = BoxUp();
                GD.Print($"live: social {step}: {Box()}");
                if (up)
                {
                    if (a.Length > 2) MessageBoxLayer.Instance.Type(string.Join(':', a[2..]));
                    await frames(30);
                    shot($"club_{Arg(1)}.png");
                    MessageBoxLayer.Instance.Click(0);
                }
                await frames(60 * 4);
                GD.Print($"live: social {step} after: {ClubLine()}");
                shot($"club_{Arg(1)}_after.png");
                check($"the club {Arg(1)} box opened", up);
                return true;
            }
            case "clublog":
                GD.Print("live: social club: " + ClubLine());
                return true;
            case "mailopen":     // the mail list opened as O does; the book and a shot
            {
                bool opened = hud.OpenMailScripted();
                await frames(120);
                GD.Print($"live: social mailopen: opened {opened}, {MailLine()}");
                shot("mail_open.png");
                check("the mail list opens", hud.MailList != null);
                return true;
            }
            case "mailclick":    // mailclick:<path with / between the steps>: a click in the mail list (HudScene.ClickMail), the book after 2 s
            {
                string path = string.Join(':', a.Skip(1));     // the path's own steps hold colons (tab:n, row:n)
                bool hit = hud.ClickMail(path.Split('/'));
                await frames(120);
                GD.Print($"live: social {step}: hit {hit}, {MailLine()}, {Box()}, notices {hud.SystemNoticesScripted}");
                shot($"mail_{Sanitize(path)}.png");
                check($"the mail list click {path} lands", hit);
                return true;
            }
            case "mailsend":     // mailsend:<receiver>:<title>:<content>: the send window opened from the list's button path, filled and sent
            {
                bool open = hud.OpenMailSendScripted();
                await frames(90);
                bool filled = hud.FillMailScripted(Arg(1), Arg(2), string.Join(':', a.Skip(3)));
                await frames(30);
                var sent = filled ? hud.SendMailScripted() : null;
                await frames(30);
                shot($"mailsend_{Sanitize(Arg(1))}.png");
                await frames(60 * 3);
                GD.Print($"live: social {step}: open {open}, sent {sent}, window up after {hud.MailSendOpenScripted}, {MailLine()}");
                check("the mail send window opened and sent", open && sent != null);
                return true;
            }
            case "maillog":
                GD.Print($"live: social mail: {MailLine()}, notices {hud.SystemNoticesScripted}");
                return true;
            case "mentorlog":
                GD.Print("live: social mentoring: " + MentorLine() + " | " + hud.MentoringStateLines());
                return true;
            case "mentorinvite": // mentorinvite:<name>: from the open invite window's mentor frame, the invite by name (onInviteMentee)
            {
                var c = hud.InviteMentoringScripted;
                bool handled = c?.OnCallback("onInviteMentee", new object[] { Arg(1) }) == true;
                await frames(60 * 3);
                GD.Print($"live: social {step}: window {c != null}, handled {handled}, {Box()}, {MentorLine()}");
                shot($"mentor_invite.png");
                check("the mentee invite went from the invite window", handled);
                return true;
            }
            case "mentoranswer": // mentoranswer:<yes|no>: the mentee page's invite window, the first mentor request accepted (its box OK) or rejected
            {
                await until(() => hud.MentoringOpenScripted, 60 * 10);
                bool open = hud.OpenInviteMentoringScripted(false);
                await until(() => Mentoring.MentorCount > 0, 60 * 20);
                await frames(60);
                shot("mentor_requests.png");
                var c = hud.InviteMentoringScripted;
                var m = Mentoring.Mentors.FirstOrDefault();
                GD.Print($"live: social {step}: window {open}, requests {Mentoring.MentorCount}, first {m?.Name}");
                if (c != null && m != null)
                {
                    if (Arg(1) == "no") c.OnCallback("OnRejectMentoring", new object[] { m.A.ToString() });
                    else
                    {
                        c.OnCallback("OnAcceptMentoring", new object[] { m.A.ToString(), m.Name });
                        await until(BoxUp, 60 * 5);
                        GD.Print($"live: social {step}: {Box()}");
                        shot("mentor_accept_box.png");
                        MessageBoxLayer.Instance?.Click(0);
                    }
                }
                await frames(60 * 4);
                GD.Print($"live: social {step} after: {MentorLine()}");
                shot($"mentor_{Arg(1)}_after.png");
                check("a mentor request was there to answer", c != null && m != null);
                return true;
            }
        }
        return false;
    }

    static string Sanitize(string s) => new string(s.Select(ch => char.IsLetterOrDigit(ch) ? ch : '_').ToArray());

    string PartyLine() =>
        $"in party {Party.IsInParty}, leader {Party.LeaderId}, members [" +
        string.Join("; ", Party.Members.Select(m => $"{m.User.Name} {m.CharacterId} hp {m.User.Hp}/{m.User.MaxHp} map {m.User.MapId} offline {m.Offline} leader {m.Leader} ready {m.ReadyState}")) + "]";

    string ClubLine() =>
        "clubs [" + string.Join("; ", Clubs.Clubs.Select(c =>
            $"{c.Id} \"{c.Name}\" state {c.State} leader {c.LeaderName} buff {c.BuffId}/{c.BuffLevel} members {string.Join(",", c.Members.Select(m => m.Info.Name))}")) + "]";

    string MailLine() =>
        $"mails {Mails.Mails.Count} unread {Mails.Unread} [" +
        string.Join("; ", Mails.Mails.Select(m => $"{m.Id} kind {m.Kind} from {m.Sender} \"{m.Title}\" read {m.IsRead} items {m.Attachments.Count(x => x != null)} unreceived {m.UnreceivedAttachmentCount}")) + "]";

    string MentorLine() =>
        $"mentors [{string.Join("; ", Mentoring.Mentors.Select(m => $"{m.Name} {m.A} online {m.Online}"))}] mentees [{string.Join("; ", Mentoring.Mentees.Select(m => $"{m.Name} {m.A} online {m.Online}"))}]";
}
#endif
