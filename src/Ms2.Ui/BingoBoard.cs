using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Quest;

namespace Ms2.Ui;

/// <summary>
/// What UIBingoEventDialog (0x4f83, client/ms2/uibingoeventdialog.cpp) reads outside its movie and the board rules it computes: the held bingo
/// event (CGameEventValueBingo), the bag counts of the two marking items, the server time, and the packet sender. The board is the numbers 1 to 25
/// shuffled with the stage the server sent (BuildBoard FUN_140bb1580: ShuffleWithSeed @0x1401cdae0); a line is a row, a column or a diagonal whose
/// five numbers are all checked (CalcCompletedLines, BingoContext::CountLines @0x140406550).
/// </summary>
public sealed class BingoBoard
{
    public const int Size = 5, CellCount = 25, LineCount = 12, RewardCount = 8;

    /// <summary>CGameEventValueBingo::Get (null without a running event).</summary>
    public Func<BingoEvent> Event = () => null;
    /// <summary>GetServerTime.</summary>
    public Func<long> ServerNow = () => 0;
    /// <summary>GetItemRank(item id): the item table's own rank.</summary>
    public Func<int, int> ItemRank = _ => 0;
    /// <summary>GetItemCountByFilter(item id, rank): the bag's count of the item at the rank.</summary>
    public Func<int, int, int> ItemCount = (_, _) => 0;
    public Action<IOutPacket> Send = _ => { };

    /// <summary>ShuffleWithSeed (buffercryptmanager.cpp:210): Unk_Random(seed), then from the back j = Next() % (i + 1), swapping i and j.</summary>
    public static void Shuffle(IList<int> items, int seed)
    {
        var r = new QuestRandom(seed);
        for (int i = items.Count - 1; i > 0; i--)
        {
            int j = (int)(r.Next() % (uint)(i + 1));
            if (i != j) (items[i], items[j]) = (items[j], items[i]);
        }
    }

    /// <summary>BuildBoard's first part: 1 to 25 shuffled by the stage.</summary>
    public static List<int> MakeBoard(int stage)
    {
        var board = new List<int>(CellCount);
        for (int n = 1; n <= CellCount; n++) board.Add(n);
        Shuffle(board, stage);
        return board;
    }

    /// <summary>The five cells of line <paramref name="line"/> (UpdateCompletedLines): 0 to 4 the cells i + 5k, 5 to 9 the cells 5(i - 5) + k, 10 the
    /// diagonal, 11 the other one.</summary>
    public static int[] LineCells(int line)
    {
        var cells = new int[Size];
        for (int k = 0; k < Size; k++)
            cells[k] = line < 5 ? line + k * Size : line < 10 ? (line - 5) * Size + k : line == 10 ? k * Size + k : 4 * (k + 1);
        return cells;
    }

    /// <summary>CalcCompletedLines: which of the twelve lines have all five numbers checked.</summary>
    public static bool[] CalcLines(IReadOnlyList<int> board, ICollection<int> checkedNumbers)
    {
        var done = new bool[LineCount];
        if (board.Count != CellCount) return done;
        for (int i = 0; i < LineCount; i++)
        {
            done[i] = true;
            foreach (int cell in LineCells(i))
                if (!checkedNumbers.Contains(board[cell])) { done[i] = false; break; }
        }
        return done;
    }

    /// <summary>BingoContext::CountLines: the completed lines of the board of a stage.</summary>
    public static int CountLines(int stage, ICollection<int> checkedNumbers) => CalcLines(MakeBoard(stage), checkedNumbers).Count(l => l);

    /// <summary>ParseIntArray: a comma separated list read with atoi (an empty part is 0).</summary>
    public static List<int> ParseIntArray(string s) => SnowmanBoard.ParseIntArray(s);

    /// <summary>GetItemCountByFilter of the free item (0 without an event).</summary>
    public int FreeCount() => Event() is { } e ? ItemCount(e.FreeItemId, ItemRank(e.FreeItemId)) : 0;
    /// <summary>GetItemCountByFilter of the cash item (0 without an event).</summary>
    public int CashCount() => Event() is { } e ? ItemCount(e.CashItemId, ItemRank(e.CashItemId)) : 0;

    /// <summary>vfunc_65: EventReward 0x14.</summary>
    public void SendOpen() => Send(new BingoOpenRequest());

    /// <summary>OnMessage's yes: EventReward 0x16 with the marking item (state 1 the free one, 2 the cash one) and the number.</summary>
    public bool SendCheck(int state, int number)
    {
        if (Event() is not { } e || state is not (1 or 2)) return false;
        Send(new BingoCheckRequest(state == 1 ? e.FreeItemId : e.CashItemId, number));
        return true;
    }

    /// <summary>SendEventRewardMode23: EventReward 0x17 with the reward's index.</summary>
    public void SendReward(int index) => Send(new BingoRewardRequest(index));
}
