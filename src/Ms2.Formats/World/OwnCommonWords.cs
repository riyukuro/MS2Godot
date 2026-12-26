namespace Ms2.Formats.World;

/// <summary>
/// Our own common strings (<see cref="GameStrings.OwnCommonText"/>) in the languages beside English, by string folder, written with
/// escapes: the limit break's item name, price and refusals. A row of the data in the player's language wins.
/// </summary>
public static class OwnCommonWords
{
    /// <summary>The rows of a string folder; null for English and a folder we have none for.</summary>
    public static IReadOnlyDictionary<string, string> Of(string language) => language != null ? Rows.GetValueOrDefault(language) : null;

    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Rows =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
    {
        ["de"] = new Dictionary<string, string>
        {
            ["s_word_item_unlimited_enchant"] = "*{0} {1}",
            ["s_unlimited_enchant_fee"] = "Kosten {0}<Img Src='export_common_icon_meso' vspace='-4'></Img>",
            ["s_unlimited_enchant_err_invalid_item"] = "Dieser Gegenstand kann sein Limit nicht \u00FCberschreiten.",
            ["s_unlimited_enchant_err_lack_ingredient"] = "Du hast nicht genug Materialien.",
            ["s_unlimited_enchant_err_lack_meso"] = "Du hast nicht genug Mesos.",
            ["s_unlimited_enchant_err_max_unlimited_grade"] = "Dieser Gegenstand hat die h\u00F6chste Stufe schon erreicht.",
            ["s_unlimited_enchant_err_system"] = "Systemfehler {0}",
        },
        ["pt"] = new Dictionary<string, string>
        {
            ["s_word_item_unlimited_enchant"] = "*{0} {1}",
            ["s_unlimited_enchant_fee"] = "Custo {0}<Img Src='export_common_icon_meso' vspace='-4'></Img>",
            ["s_unlimited_enchant_err_invalid_item"] = "Este item n\u00E3o pode passar do limite.",
            ["s_unlimited_enchant_err_lack_ingredient"] = "Voc\u00EA n\u00E3o tem materiais suficientes.",
            ["s_unlimited_enchant_err_lack_meso"] = "Voc\u00EA n\u00E3o tem mesos suficientes.",
            ["s_unlimited_enchant_err_max_unlimited_grade"] = "Este item j\u00E1 est\u00E1 no n\u00EDvel m\u00E1ximo.",
            ["s_unlimited_enchant_err_system"] = "Erro do sistema {0}",
        },
        ["fr"] = new Dictionary<string, string>
        {
            ["s_word_item_unlimited_enchant"] = "*{0} {1}",
            ["s_unlimited_enchant_fee"] = "Co\u00FBt {0}<Img Src='export_common_icon_meso' vspace='-4'></Img>",
            ["s_unlimited_enchant_err_invalid_item"] = "Cet objet ne peut pas d\u00E9passer sa limite.",
            ["s_unlimited_enchant_err_lack_ingredient"] = "Vous n'avez pas assez de mat\u00E9riaux.",
            ["s_unlimited_enchant_err_lack_meso"] = "Vous n'avez pas assez de mesos.",
            ["s_unlimited_enchant_err_max_unlimited_grade"] = "Cet objet est d\u00E9j\u00E0 au niveau maximal.",
            ["s_unlimited_enchant_err_system"] = "Erreur syst\u00E8me {0}",
        },
        ["es"] = new Dictionary<string, string>
        {
            ["s_word_item_unlimited_enchant"] = "*{0} {1}",
            ["s_unlimited_enchant_fee"] = "Coste {0}<Img Src='export_common_icon_meso' vspace='-4'></Img>",
            ["s_unlimited_enchant_err_invalid_item"] = "Este objeto no puede superar su l\u00EDmite.",
            ["s_unlimited_enchant_err_lack_ingredient"] = "No tienes suficientes materiales.",
            ["s_unlimited_enchant_err_lack_meso"] = "No tienes suficientes mesos.",
            ["s_unlimited_enchant_err_max_unlimited_grade"] = "Este objeto ya est\u00E1 en el nivel m\u00E1ximo.",
            ["s_unlimited_enchant_err_system"] = "Error del sistema {0}",
        },
        ["cn"] = new Dictionary<string, string>
        {
            ["s_word_item_unlimited_enchant"] = "*{0} {1}",
            ["s_unlimited_enchant_fee"] = "\u8D39\u7528 {0}<Img Src='export_common_icon_meso' vspace='-4'></Img>",
            ["s_unlimited_enchant_err_invalid_item"] = "\u6B64\u9053\u5177\u65E0\u6CD5\u7A81\u7834\u4E0A\u9650\u3002",
            ["s_unlimited_enchant_err_lack_ingredient"] = "\u6750\u6599\u4E0D\u8DB3\u3002",
            ["s_unlimited_enchant_err_lack_meso"] = "\u91D1\u5E01\u4E0D\u8DB3\u3002",
            ["s_unlimited_enchant_err_max_unlimited_grade"] = "\u6B64\u9053\u5177\u5DF2\u8FBE\u5230\u6700\u9AD8\u7A81\u7834\u7B49\u7EA7\u3002",
            ["s_unlimited_enchant_err_system"] = "\u7CFB\u7EDF\u9519\u8BEF {0}",
        },
        ["jp"] = new Dictionary<string, string>
        {
            ["s_word_item_unlimited_enchant"] = "*{0} {1}",
            ["s_unlimited_enchant_fee"] = "\u8CBB\u7528 {0}<Img Src='export_common_icon_meso' vspace='-4'></Img>",
            ["s_unlimited_enchant_err_invalid_item"] = "\u3053\u306E\u30A2\u30A4\u30C6\u30E0\u306F\u9650\u754C\u3092\u8D85\u3048\u3089\u308C\u307E\u305B\u3093\u3002",
            ["s_unlimited_enchant_err_lack_ingredient"] = "\u7D20\u6750\u304C\u8DB3\u308A\u307E\u305B\u3093\u3002",
            ["s_unlimited_enchant_err_lack_meso"] = "\u30E1\u30BD\u304C\u8DB3\u308A\u307E\u305B\u3093\u3002",
            ["s_unlimited_enchant_err_max_unlimited_grade"] = "\u3053\u306E\u30A2\u30A4\u30C6\u30E0\u306F\u3059\u3067\u306B\u6700\u9AD8\u6BB5\u968E\u3067\u3059\u3002",
            ["s_unlimited_enchant_err_system"] = "\u30B7\u30B9\u30C6\u30E0\u30A8\u30E9\u30FC {0}",
        },
        ["kr"] = new Dictionary<string, string>
        {
            ["s_word_item_unlimited_enchant"] = "*{0} {1}",
            ["s_unlimited_enchant_fee"] = "\uAC00\uACA9 {0}<Img Src='export_common_icon_meso' vspace='-4'></Img>",
            ["s_unlimited_enchant_err_invalid_item"] = "\uC774 \uC7A5\uBE44\uB294 \uD55C\uACC4\uB97C \uB118\uC744 \uC218 \uC5C6\uC2B5\uB2C8\uB2E4.",
            ["s_unlimited_enchant_err_lack_ingredient"] = "\uAC00\uC9C4 \uC7AC\uB8CC\uAC00 \uBAA8\uC790\uB78D\uB2C8\uB2E4.",
            ["s_unlimited_enchant_err_lack_meso"] = "\uAC00\uC9C4 \uBA54\uC18C\uAC00 \uBAA8\uC790\uB78D\uB2C8\uB2E4.",
            ["s_unlimited_enchant_err_max_unlimited_grade"] = "\uC774\uBBF8 \uAC00\uC7A5 \uB192\uC740 \uB2E8\uACC4\uC5D0 \uC624\uB978 \uC7A5\uBE44\uC785\uB2C8\uB2E4.",
            ["s_unlimited_enchant_err_system"] = "\uC2DC\uC2A4\uD15C \uC624\uB958: {0}",
        },
    };
}
