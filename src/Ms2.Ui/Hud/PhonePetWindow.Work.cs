using Ms2.Ui.Phone;

namespace Ms2.Ui.Hud;

/// <summary>The pages that use pets or items up: the fusion, the evolution and the change of the talents.</summary>
public sealed partial class PhonePetWindow
{
    const int PutColumns = 5;

    // ---- fusion and evolution

    void BuildWork(bool evolution)
    {
        figure = default;
        var w = View.Work;
        if (w.Target == null) { Nothing(pet, T(evolution ? "$s_petsystem_evolution_selected" : "$s_petsystem_compose_selected")); return; }
        var c = ContentOf(pet);
        int g = M.Gap, y = w.Result != null ? Under(w.Note, Pair(w, c.Y), "pet") : Head(w.Target, w.Name, w.Note, ColorOf(w.Target), c.Y);
        Gauge(pet.Parts, "level", new PhoneRect(c.X, y, c.W, M.S(42)), w.Full ? 1 : w.Part, w.Full ? "MAX" : PhoneMarkup.Text(w.BarText));
        y += M.S(42) + g;
        if (w.Message.Length > 0) y = Under(w.Message, y, "message", PhoneKit.Gold) - g;
        if (w.Done) { Ends(y, FootTop + M.Foot); return; }
        // on a small screen the slots keep a finger's size and stand closer together, or one less in a row
        int cell = Math.Max(M.Tap, (c.W + g) / PutColumns - g), columns = Math.Min(PutColumns, (c.W + g / 2) / (cell + g / 2));
        int step = cell + Math.Min(g, (c.W - columns * cell) / (columns - 1));
        int foot = FootTop - Read(44);
        string cost = T(evolution ? "$s_petsystem_evolution_cost" : "$s_petsystem_compose_cost") + " " + PhoneMarkup.Text(w.Cost);
        pet.Parts.Add(Kit.Text("cost", cost, Read(42), PhoneKit.White, c.X + g, foot, width: c.W - 2 * g));
        string sale = PhoneMarkup.Text(w.Sale);
        if (sale.Length > 0) pet.Parts.Add(Kit.Text("sale", sale, Read(36), Good, c.X + g, foot - Read(58), width: c.W - 2 * g));
        int limit = foot - Read(sale.Length > 0 ? 84 : 28), high = (w.Put.Count - 1) / columns * step + cell, filled = 0;
        bool rolls = Rolls(y + high, limit);
        if (rolls) Roll(new PhoneRect(c.X, y, c.W, Math.Max(1, (limit - y + step - cell) / step) * step - step + cell), high, step);     // whole rows
        for (int i = 0; i < w.Put.Count; i++)
        {
            int n = i;
            var put = w.Put[i];
            var p = CellAt("put " + Id(i), new PhoneRect((rolls ? 0 : c.X) + i % columns * step, (rolls ? 0 : y) + i / columns * step, cell, cell), put, put.Slot == null ? null : () => View.TakeBack(n), "put");
            p.Key = put.Binding;
            if (put.Slot != null) (p.Hold, filled) = (() => TellOf(put, pet), n + 1);
            (rolls ? pet.List.Parts : pet.Parts).Add(p);
        }
        // what was just put in shows
        if (rolls && filled > shown) pet.List.Show(pet.List.Parts[filled - 1]);
        shown = filled;
        Act(pet, T(evolution ? "$s_petsystem_evolution_button" : "$s_petsystem_compose_button"), w.CanSubmit, "", View.Submit);
    }

    int shown;

    /// <summary>What does not fit above its limit in the smallest texts is a list there: the screen of a small phone.</summary>
    bool Rolls(int bottom, int limit)
    {
        Ends(bottom, limit);
        return grow <= 1 && bottom > limit;
    }

    void Roll(PhoneRect view, int content, int row = 0)
    {
        var l = pet.List;
        (l.View, l.Rim, l.Row, l.Content) = (view, M.Rim, row, content);
        Barred(pet);
    }

    /// <summary>The pets to work on and what is used up for it. A picked pet leads on to what it needs.</summary>
    void BuildCards(string cards, string food)
    {
        var w = View.Work;
        var view = Two(T(cards), T(food));
        if (Second) Cells(view, "food", w.Food, -1, i => View.PickFood(i));
        else Cells(view, "card", w.Cards, w.Mark, i => { View.PickCard(i); if (View.Work.Target != null) ShowList(true); });
    }

    // ---- the talents

    void BuildTalentWork()
    {
        figure = default;
        var r = View.Remake;
        if (r.Phase == PetRemakeLook.Nothing || r.Target == null) { Nothing(pet, T("$s_petsystem_remakeoption_msg") + "\n" + T("$s_petsystem_remakeoption_selected")); return; }
        var c = ContentOf(pet);
        int g = M.Gap, y = Head(r.Target, r.Name, r.Count, ColorOf(r.Target), c.Y);
        if (r.Phase == PetRemakeLook.Choosing) { Under(T("$s_petsystem_remakeoption_select_option"), y, "hint"); return; }
        int end = FootTop - g;
        if (r.Phase == PetRemakeLook.Picked)
        {
            int line = Read(60), slot = M.Tap, at = FootTop - g - line - slot - Read(50), cell = r.Price.Count == 0 ? c.W : (c.W + g) / Math.Max(2, r.Price.Count) - g;
            end = r.Price.Count > 0 ? at : FootTop - g - line;
            // all counts in one size, the outer ones as far from the edge as every text
            int small = Read(38);
            foreach (var (_, count) in r.Price) small = Math.Min(small, Kit.Fit(PhoneMarkup.Text(count), small, cell - 2 * g, double.MaxValue, 1).Size);
            for (int i = 0; i < r.Price.Count; i++)
            {
                var (item, count) = r.Price[i];
                int x = c.X + i * (cell + g);
                pet.Parts.Add(CellAt("price " + Id(i), new PhoneRect(x + (cell - slot) / 2, at, slot, slot), item, () => TellOf(item, pet), "price"));
                pet.Parts.Add(Kit.Text("price count " + Id(i), PhoneMarkup.Text(count), small, PhoneKit.White, x + cell / 2, at + slot + Read(28), PhoneAlign.Middle, cell - 2 * g));
            }
            int foot = FootTop - Read(38);
            string sale = PhoneMarkup.Text(r.Sale);
            if (r.Fee.Length > 0) pet.Parts.Add(Kit.Text("fee", PhoneMarkup.Text(r.Fee), Read(42), PhoneKit.White, c.X + g, foot, width: sale.Length > 0 ? c.W / 2 - g : c.W - 2 * g));
            if (sale.Length > 0) pet.Parts.Add(Kit.Text("sale", sale, Read(36), Good, c.Right - g, foot, PhoneAlign.Right, c.W / 2 - g));
        }
        int before = pet.Parts.Count, bottom = Talents(pet.Parts, c.X, y);
        if (Rolls(bottom, end))
        {
            pet.Parts.RemoveRange(before, pet.Parts.Count - before);
            Roll(new PhoneRect(c.X, y, c.W, Math.Max(1, end - g - y)), bottom - y - g);
            Talents(pet.List.Parts, 0, 0);
        }
        Act(pet, PhoneMarkup.Text(r.Button), r.CanSubmit, "", View.ChangeTalents);
    }

    /// <summary>The talents of the picked pet, with a lock on each where they can be kept; the y after them.</summary>
    int Talents(List<PhonePart> parts, int x, int y)
    {
        var r = View.Remake;
        int g = M.Gap, wide = ContentOf(pet).W, n = 0, row = Math.Max(M.Tap, Read(110));
        foreach (var line in PhoneMarkup.Paragraphs(r.Options, PhoneKit.White))
        {
            int i = n++;
            if (r.CanLock && i < r.OptionCount)
            {
                bool on = Locked(i);
                var p = Card("lock " + Id(i), new PhoneRect(x, y, wide, row), () => View.PressLock(i), on ? PhoneLook.CardOn : PhoneLook.Card);
                p.Key = on ? "on" : "off";
                int pic = M.S(64);
                p.Icons.Add(new PhoneIcon(on ? "locked" : "unlocked", new PhoneRect(p.Box.Right - pic - g, y + (row - pic) / 2, pic, pic)));
                var (lines, size) = Kit.Fit(Joined(line), Read(38), wide - pic - 4 * g, Read(110), 2);
                int step = PhoneKit.LinePitch(size);
                for (int k = 0; k < lines.Length; k++) Kit.Put(p, lines[k], size, on ? PhoneKit.Gold : PhoneKit.White, p.Box.X + g, y + row / 2 + (2 * k - lines.Length + 1) * step / 2, wide - pic - 4 * g);
                parts.Add(p);
                y += row + g;
            }
            else y = Kit.Paragraph(parts, "talent " + Id(i), line, Read(38), x + g, y, wide - 2 * g);
        }
        return y;
    }
    bool Locked(int i) { foreach (int n in View.Locks) if (n == i) return true; return false; }
    static string Joined(List<PhoneRun> runs) => string.Concat(runs.Select(static r => r.Text));

    void BuildRemakeCards()
    {
        var r = View.Remake;
        PhoneRect view;
        if (r.HasFood) view = Two(T("$s_petsystem_remakeoption_title1"), T("$s_petsystem_remakeoption_title2"));
        else
        {
            var c = ContentOf(list);
            list.Parts.Add(Kit.Text("heading", T("$s_petsystem_remakeoption_title1"), Read(46), PhoneKit.Gold, c.X + M.Gap, c.Y + Read(40), width: c.W - 2 * M.Gap));
            view = Under(c, Read(80));
        }
        if (r.HasFood && Second) Cells(view, "food", r.Food, r.FoodMark, i => View.PickLockItem(i));
        else Cells(view, "card", r.Cards, r.Mark, i => View.PickRemade(i));
    }

    /// <summary>The old and the new talents side by side; the picked ones stay. The button is not where the last tap was.</summary>
    void BuildChoice()
    {
        var r = View.Remake;
        list.List.Clear();
        Barred(list);
        var c = ContentOf(list);
        int g = M.Gap, wide = (c.W - g) / 2;
        for (int i = 0; i < 2; i++)
        {
            int n = i;
            bool on = View.Choice == i;
            var box = new PhoneRect(c.X + i * (wide + g), c.Y, wide, c.H);
            var p = Card("choice " + Id(i), box, () => View.Choose(n), on ? PhoneLook.CardOn : PhoneLook.Card);
            (p.Chosen, p.Row, p.Key) = (on, "choices", on ? "on" : "off");
            list.Parts.Add(p);
            int y = box.Y + 2 * g, line = 0;
            foreach (var text in PhoneMarkup.Paragraphs(i == 0 ? r.Options : r.NewOptions, PhoneKit.White)) y = Kit.Paragraph(list.Parts, "choice " + Id(i) + " line " + Id(line++), text, Read(40), box.X + 2 * g, y, wide - 4 * g);
            Ends(y, box.Bottom - g);
        }
        Act(list, PhoneMarkup.Text(r.Button), r.CanSubmit, "", View.ChangeTalents);
    }
}
