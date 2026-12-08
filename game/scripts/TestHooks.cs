using Godot;

namespace Ms2Godot;

/// <summary>
/// The test, perf, live-run and debug hooks of the game: environment variables and command-line options that drive an
/// automated run (shots, the perf gate, the live steppers, the probes) and change nothing a player sets. They exist only
/// where MS2_TESTHOOKS is defined (every configuration except ExportRelease, see game/MS2Godot.csproj); in the release
/// export every read here returns nothing and the names below are null constants, so the export carries none of the
/// strings. A setting a player or a packager may set (MS2_DATA, MS2_NIFXML, MS2_ANIM_BAKE, MS2_R2R, MS2_GC_LATENCY,
/// MS2_GC_COMPACT_ON_LOAD, MS2_UICACHE, --options-file, --language, the launcher's --ticket/--ip/--port) is read
/// directly, not through here. tools/hooks/check-test-hooks.py fails a read of the environment or the command line
/// outside this class, an #if MS2_TESTHOOKS block and that list.
/// </summary>
public static class TestHooks
{
    /// <summary>The environment variable <paramref name="name"/> (a <see cref="Hook"/> constant), or null in the release export.</summary>
    public static string Env(string name)
#if MS2_TESTHOOKS
        => name == null ? null : System.Environment.GetEnvironmentVariable(name);
#else
        => null;
#endif

    /// <summary>The command-line options after "--" (a project run through the editor binary), or none in the release export.</summary>
    public static string[] Args()
#if MS2_TESTHOOKS
        => OS.GetCmdlineUserArgs();
#else
        => System.Array.Empty<string>();
#endif
}

/// <summary>
/// The names <see cref="TestHooks.Env"/> reads (a constant is the variable's name without its MS2_ prefix). In the release
/// export each is a null constant (the compiler puts null at every use), so no variable name is left in the assembly, only
/// these null constants. Keep the two lists the same (tools/hooks/check-test-hooks.py checks).
/// </summary>
public static class Hook
{
#if MS2_TESTHOOKS
    public const string GC_GEN0SIZE = "DOTNET_GCgen0size";
    public const string ANIM_BAKE_WAIT = "MS2_ANIM_BAKE_WAIT";
    public const string BREAKABLE_STATE = "MS2_BREAKABLE_STATE";
    public const string CHATGM_TEXT = "MS2_CHATGM_TEXT";
    public const string CHECK_SCENE = "MS2_CHECK_SCENE";
    public const string DSWEEP_ENTER = "MS2_DSWEEP_ENTER";
    public const string DSWEEP_OUT = "MS2_DSWEEP_OUT";
    public const string FRAMEPROBE = "MS2_FRAMEPROBE";
    public const string FRAMEPROBE_GPU = "MS2_FRAMEPROBE_GPU";
    public const string FXLOG = "MS2_FXLOG";
    public const string GCLOG = "MS2_GCLOG";
    public const string GUIDE_DEBUG = "MS2_GUIDE_DEBUG";
    public const string IUCENSUS = "MS2_IUCENSUS";
    public const string LIVE_ACCOUNT = "MS2_LIVE_ACCOUNT";
    public const string LIVE_AUTO = "MS2_LIVE_AUTO";
    public const string LIVE_BAG_ITEM = "MS2_LIVE_BAG_ITEM";
    public const string LIVE_BAG_KEEP = "MS2_LIVE_BAG_KEEP";
    public const string LIVE_BM = "MS2_LIVE_BM";
    public const string LIVE_BM_SHOTS = "MS2_LIVE_BM_SHOTS";
    public const string LIVE_BUFF_SHOTS = "MS2_LIVE_BUFF_SHOTS";
    public const string LIVE_BUFF_SHOT_FRAMES = "MS2_LIVE_BUFF_SHOT_FRAMES";
    public const string LIVE_CHAR = "MS2_LIVE_CHAR";
    public const string LIVE_CHAT = "MS2_LIVE_CHAT";
    public const string LIVE_CHAT_SHOTS = "MS2_LIVE_CHAT_SHOTS";
    public const string LIVE_CHECK_LOG = "MS2_LIVE_CHECK_LOG";
    public const string LIVE_COMBAT_ITEM = "MS2_LIVE_COMBAT_ITEM";
    public const string LIVE_COMBAT_MESO = "MS2_LIVE_COMBAT_MESO";
    public const string LIVE_COMBAT_MESO_ITEM = "MS2_LIVE_COMBAT_MESO_ITEM";
    public const string LIVE_COMBAT_MOB = "MS2_LIVE_COMBAT_MOB";
    public const string LIVE_COMBAT_MOBS = "MS2_LIVE_COMBAT_MOBS";
    public const string LIVE_COMBAT_PRESSES = "MS2_LIVE_COMBAT_PRESSES";
    public const string LIVE_COMBAT_SHOTS = "MS2_LIVE_COMBAT_SHOTS";
    public const string LIVE_COMBAT_SKILL = "MS2_LIVE_COMBAT_SKILL";
    public const string LIVE_COMBAT_STEP = "MS2_LIVE_COMBAT_STEP";
    public const string LIVE_COMBAT_WEAPON = "MS2_LIVE_COMBAT_WEAPON";
    public const string LIVE_CREATE = "MS2_LIVE_CREATE";
    public const string LIVE_CREATE_GUIDE = "MS2_LIVE_CREATE_GUIDE";
    public const string LIVE_CREATE_JOB = "MS2_LIVE_CREATE_JOB";
    public const string LIVE_CREATE_SHOTS = "MS2_LIVE_CREATE_SHOTS";
    public const string LIVE_DELETE = "MS2_LIVE_DELETE";
    public const string LIVE_DELETE_NAME = "MS2_LIVE_DELETE_NAME";
    public const string LIVE_DUMP = "MS2_LIVE_DUMP";
    public const string LIVE_DUNGEON_FIELD = "MS2_LIVE_DUNGEON_FIELD";
    public const string LIVE_DUNGEON_ROOMS = "MS2_LIVE_DUNGEON_ROOMS";
    public const string LIVE_EMOTE = "MS2_LIVE_EMOTE";
    public const string LIVE_EMOTE_SHOTS = "MS2_LIVE_EMOTE_SHOTS";
    public const string LIVE_ENCHANT_MODE = "MS2_LIVE_ENCHANT_MODE";
    public const string LIVE_ENCHANT_WORN = "MS2_LIVE_ENCHANT_WORN";
    public const string LIVE_EQUIP_DIRECT = "MS2_LIVE_EQUIP_DIRECT";
    public const string LIVE_FPS_SHOTS = "MS2_LIVE_FPS_SHOTS";
    public const string LIVE_FX_TRACE = "MS2_LIVE_FX_TRACE";
    public const string LIVE_GUIDE_STEP = "MS2_LIVE_GUIDE_STEP";
    public const string LIVE_GUILD_MARK_IMAGE = "MS2_LIVE_GUILD_MARK_IMAGE";
    public const string LIVE_GUILD_NAME = "MS2_LIVE_GUILD_NAME";
    public const string LIVE_GUILD_SHOTS = "MS2_LIVE_GUILD_SHOTS";
    public const string LIVE_GUILD_STEP = "MS2_LIVE_GUILD_STEP";
    public const string LIVE_HOLD = "MS2_LIVE_HOLD";
    public const string LIVE_KILL_SECS = "MS2_LIVE_KILL_SECS";
    public const string LIVE_LIFT_AT = "MS2_LIVE_LIFT_AT";
    public const string LIVE_LOCK_ITEM = "MS2_LIVE_LOCK_ITEM";
    public const string LIVE_LOOT_FINISH = "MS2_LIVE_LOOT_FINISH";
    public const string LIVE_LOOT_KILLS = "MS2_LIVE_LOOT_KILLS";
    public const string LIVE_LOOT_NO_REFUSAL = "MS2_LIVE_LOOT_NO_REFUSAL";
    public const string LIVE_MAIL_SHOTS = "MS2_LIVE_MAIL_SHOTS";
    public const string LIVE_MAIL_STEPS = "MS2_LIVE_MAIL_STEPS";
    public const string LIVE_MAIL_TABS = "MS2_LIVE_MAIL_TABS";
    public const string LIVE_MAIL_WARP = "MS2_LIVE_MAIL_WARP";
    public const string LIVE_MESOBURST_PRESSES = "MS2_LIVE_MESOBURST_PRESSES";
    public const string LIVE_MOB_HIT = "MS2_LIVE_MOB_HIT";
    public const string LIVE_MOB_SKILL = "MS2_LIVE_MOB_SKILL";
    public const string LIVE_MOVES = "MS2_LIVE_MOVES";
    public const string LIVE_MOVE_PROBE = "MS2_LIVE_MOVE_PROBE";
    public const string LIVE_MOVE_SHOTS = "MS2_LIVE_MOVE_SHOTS";
    public const string LIVE_MOVIE_INTO = "MS2_LIVE_MOVIE_INTO";
    public const string LIVE_NPC_NEAR = "MS2_LIVE_NPC_NEAR";
    public const string LIVE_NPC_WAIT = "MS2_LIVE_NPC_WAIT";
    public const string LIVE_ORB_DRAIN = "MS2_LIVE_ORB_DRAIN";
    public const string LIVE_ORB_SCALE = "MS2_LIVE_ORB_SCALE";
    public const string LIVE_PACKETS = "MS2_LIVE_PACKETS";
    public const string LIVE_PARTY = "MS2_LIVE_PARTY";
    public const string LIVE_PARTY_CMD = "MS2_LIVE_PARTY_CMD";
    public const string LIVE_PARTY_SHOTS = "MS2_LIVE_PARTY_SHOTS";
    public const string LIVE_PREVIEW_CMDS = "MS2_LIVE_PREVIEW_CMDS";
    public const string LIVE_PREVIEW_PET = "MS2_LIVE_PREVIEW_PET";
    public const string LIVE_PREVIEW_SHOTS = "MS2_LIVE_PREVIEW_SHOTS";
    public const string LIVE_PREVIEW_UGC = "MS2_LIVE_PREVIEW_UGC";
    public const string LIVE_PROFILE_IMAGE = "MS2_LIVE_PROFILE_IMAGE";
    public const string LIVE_PROFILE_SHOTS = "MS2_LIVE_PROFILE_SHOTS";
    public const string LIVE_RELOGIN = "MS2_LIVE_RELOGIN";
    public const string LIVE_SKIP_BUTTON = "MS2_LIVE_SKIP_BUTTON";
    public const string LIVE_SKIP_MSG = "MS2_LIVE_SKIP_MSG";
    public const string LIVE_SOUND = "MS2_LIVE_SOUND";
    public const string LIVE_STORE_ITEM = "MS2_LIVE_STORE_ITEM";
    public const string LIVE_SWEEP_FRAMES = "MS2_LIVE_SWEEP_FRAMES";
    public const string LIVE_SWEEP_NEAR = "MS2_LIVE_SWEEP_NEAR";
    public const string LIVE_SYNC_TRACE = "MS2_LIVE_SYNC_TRACE";
    public const string LIVE_TAG_NAMES = "MS2_LIVE_TAG_NAMES";
    public const string LIVE_TAG_WATCH = "MS2_LIVE_TAG_WATCH";
    public const string LIVE_TRADE = "MS2_LIVE_TRADE";
    public const string LIVE_TURN = "MS2_LIVE_TURN";
    public const string LIVE_WALK_ONLY = "MS2_LIVE_WALK_ONLY";
    public const string LIVE_WATCH_SECONDS = "MS2_LIVE_WATCH_SECONDS";
    public const string MEMPROBE = "MS2_MEMPROBE";
    public const string MEMPROBE_S = "MS2_MEMPROBE_S";
    public const string MSEARCH_OUT = "MS2_MSEARCH_OUT";
    public const string NOGLOW = "MS2_NOGLOW";
    public const string NOPARTICLES = "MS2_NOPARTICLES";
    public const string NOSHADOW = "MS2_NOSHADOW";
    public const string PERF = "MS2_PERF";
    public const string PERF_FX = "MS2_PERF_FX";
    public const string PERF_GATE = "MS2_PERF_GATE";
    public const string PERF_GATE_ATTRIB = "MS2_PERF_GATE_ATTRIB";
    public const string PERF_GATE_CASE = "MS2_PERF_GATE_CASE";
    public const string PERF_GATE_GPU = "MS2_PERF_GATE_GPU";
    public const string PERF_GATE_INPUTS = "MS2_PERF_GATE_INPUTS";
    public const string PERF_GATE_REMOTES = "MS2_PERF_GATE_REMOTES";
    public const string PERF_INTERP = "MS2_PERF_INTERP";
    public const string PERF_MAXFPS = "MS2_PERF_MAXFPS";
    public const string PERF_MEM = "MS2_PERF_MEM";
    public const string PERF_MEM_HOLD = "MS2_PERF_MEM_HOLD";
    public const string PERF_OPEN = "MS2_PERF_OPEN";
    public const string PERF_QUIT = "MS2_PERF_QUIT";
    public const string PERF_REPEAT = "MS2_PERF_REPEAT";
    public const string PERF_SYNCCHECK = "MS2_PERF_SYNCCHECK";
    public const string PROBE_REGIONSKILL = "MS2_PROBE_REGIONSKILL";
    public const string PROFILE_SHOT = "MS2_PROFILE_SHOT";
    public const string SHELL_OPEN_LOG = "MS2_SHELL_OPEN_LOG";
    public const string STALL = "MS2_STALL";
    public const string STALL_MS = "MS2_STALL_MS";
    public const string STALL_SAMPLE_MS = "MS2_STALL_SAMPLE_MS";
#else
    public const string GC_GEN0SIZE = null;
    public const string ANIM_BAKE_WAIT = null;
    public const string BREAKABLE_STATE = null;
    public const string CHATGM_TEXT = null;
    public const string CHECK_SCENE = null;
    public const string DSWEEP_ENTER = null;
    public const string DSWEEP_OUT = null;
    public const string FRAMEPROBE = null;
    public const string FRAMEPROBE_GPU = null;
    public const string FXLOG = null;
    public const string GCLOG = null;
    public const string GUIDE_DEBUG = null;
    public const string IUCENSUS = null;
    public const string LIVE_ACCOUNT = null;
    public const string LIVE_AUTO = null;
    public const string LIVE_BAG_ITEM = null;
    public const string LIVE_BAG_KEEP = null;
    public const string LIVE_BM = null;
    public const string LIVE_BM_SHOTS = null;
    public const string LIVE_BUFF_SHOTS = null;
    public const string LIVE_BUFF_SHOT_FRAMES = null;
    public const string LIVE_CHAR = null;
    public const string LIVE_CHAT = null;
    public const string LIVE_CHAT_SHOTS = null;
    public const string LIVE_CHECK_LOG = null;
    public const string LIVE_COMBAT_ITEM = null;
    public const string LIVE_COMBAT_MESO = null;
    public const string LIVE_COMBAT_MESO_ITEM = null;
    public const string LIVE_COMBAT_MOB = null;
    public const string LIVE_COMBAT_MOBS = null;
    public const string LIVE_COMBAT_PRESSES = null;
    public const string LIVE_COMBAT_SHOTS = null;
    public const string LIVE_COMBAT_SKILL = null;
    public const string LIVE_COMBAT_STEP = null;
    public const string LIVE_COMBAT_WEAPON = null;
    public const string LIVE_CREATE = null;
    public const string LIVE_CREATE_GUIDE = null;
    public const string LIVE_CREATE_JOB = null;
    public const string LIVE_CREATE_SHOTS = null;
    public const string LIVE_DELETE = null;
    public const string LIVE_DELETE_NAME = null;
    public const string LIVE_DUMP = null;
    public const string LIVE_DUNGEON_FIELD = null;
    public const string LIVE_DUNGEON_ROOMS = null;
    public const string LIVE_EMOTE = null;
    public const string LIVE_EMOTE_SHOTS = null;
    public const string LIVE_ENCHANT_MODE = null;
    public const string LIVE_ENCHANT_WORN = null;
    public const string LIVE_EQUIP_DIRECT = null;
    public const string LIVE_FPS_SHOTS = null;
    public const string LIVE_FX_TRACE = null;
    public const string LIVE_GUIDE_STEP = null;
    public const string LIVE_GUILD_MARK_IMAGE = null;
    public const string LIVE_GUILD_NAME = null;
    public const string LIVE_GUILD_SHOTS = null;
    public const string LIVE_GUILD_STEP = null;
    public const string LIVE_HOLD = null;
    public const string LIVE_KILL_SECS = null;
    public const string LIVE_LIFT_AT = null;
    public const string LIVE_LOCK_ITEM = null;
    public const string LIVE_LOOT_FINISH = null;
    public const string LIVE_LOOT_KILLS = null;
    public const string LIVE_LOOT_NO_REFUSAL = null;
    public const string LIVE_MAIL_SHOTS = null;
    public const string LIVE_MAIL_STEPS = null;
    public const string LIVE_MAIL_TABS = null;
    public const string LIVE_MAIL_WARP = null;
    public const string LIVE_MESOBURST_PRESSES = null;
    public const string LIVE_MOB_HIT = null;
    public const string LIVE_MOB_SKILL = null;
    public const string LIVE_MOVES = null;
    public const string LIVE_MOVE_PROBE = null;
    public const string LIVE_MOVE_SHOTS = null;
    public const string LIVE_MOVIE_INTO = null;
    public const string LIVE_NPC_NEAR = null;
    public const string LIVE_NPC_WAIT = null;
    public const string LIVE_ORB_DRAIN = null;
    public const string LIVE_ORB_SCALE = null;
    public const string LIVE_PACKETS = null;
    public const string LIVE_PARTY = null;
    public const string LIVE_PARTY_CMD = null;
    public const string LIVE_PARTY_SHOTS = null;
    public const string LIVE_PREVIEW_CMDS = null;
    public const string LIVE_PREVIEW_PET = null;
    public const string LIVE_PREVIEW_SHOTS = null;
    public const string LIVE_PREVIEW_UGC = null;
    public const string LIVE_PROFILE_IMAGE = null;
    public const string LIVE_PROFILE_SHOTS = null;
    public const string LIVE_RELOGIN = null;
    public const string LIVE_SKIP_BUTTON = null;
    public const string LIVE_SKIP_MSG = null;
    public const string LIVE_SOUND = null;
    public const string LIVE_STORE_ITEM = null;
    public const string LIVE_SWEEP_FRAMES = null;
    public const string LIVE_SWEEP_NEAR = null;
    public const string LIVE_SYNC_TRACE = null;
    public const string LIVE_TAG_NAMES = null;
    public const string LIVE_TAG_WATCH = null;
    public const string LIVE_TRADE = null;
    public const string LIVE_TURN = null;
    public const string LIVE_WALK_ONLY = null;
    public const string LIVE_WATCH_SECONDS = null;
    public const string MEMPROBE = null;
    public const string MEMPROBE_S = null;
    public const string MSEARCH_OUT = null;
    public const string NOGLOW = null;
    public const string NOPARTICLES = null;
    public const string NOSHADOW = null;
    public const string PERF = null;
    public const string PERF_FX = null;
    public const string PERF_GATE = null;
    public const string PERF_GATE_ATTRIB = null;
    public const string PERF_GATE_CASE = null;
    public const string PERF_GATE_GPU = null;
    public const string PERF_GATE_INPUTS = null;
    public const string PERF_GATE_REMOTES = null;
    public const string PERF_INTERP = null;
    public const string PERF_MAXFPS = null;
    public const string PERF_MEM = null;
    public const string PERF_MEM_HOLD = null;
    public const string PERF_OPEN = null;
    public const string PERF_QUIT = null;
    public const string PERF_REPEAT = null;
    public const string PERF_SYNCCHECK = null;
    public const string PROBE_REGIONSKILL = null;
    public const string PROFILE_SHOT = null;
    public const string SHELL_OPEN_LOG = null;
    public const string STALL = null;
    public const string STALL_MS = null;
    public const string STALL_SAMPLE_MS = null;
#endif
}
