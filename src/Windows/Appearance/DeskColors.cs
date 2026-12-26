using System.Windows.Media;

namespace GameProducerWorkbench;

// 各原生页面共用一组绘图颜色。这里统一解析原有的颜色键，
// 让导航、记录、人员和任务流程中用途相同的元素使用相同的配色。
internal sealed class DeskColors(string theme)
{
    internal Color Resolve(string key)
    {
        string Pick(string pine, string sand, string slate) => theme switch
        {
            "sand" => sand, "slate" => slate, _ => pine
        };
        // “经典浅绿”沿用原有颜色，只需为新增的颜色名称指定色值。
        string color = theme == "classic" ? key switch
        {
            Ui.Ground => "#F6F8FA",
            Ui.Sidebar => "#F2F5F7",
            Ui.Line or "#DFE7E8" => "#E2E8EC",
            Ui.Ink or "#202831" => "#1B2937",
            Ui.Muted => "#627281",
            Ui.Selected => "#E4F3EF",
            "#335FCE" => "#325C9C",
            "#BE4037" => "#AA4838",
            Ui.TitleBar or "Field" or "OnPrimary" => "#FFFFFF",
            "Primary" => Ui.Emerald,
            "FieldBorder" => "#D6E2DE",
            "Thumb" => "#C9D7D3",
            "CancelledTask" => "#8A969B",
            "Focus" => "#11836F",
            "Highlight" => "#34AD96",
            "Hover" => "#ECF6F2",
            "HoverTint" => "#10087160",
            "PressTint" => "#25087160",
            _ => key
        } : key switch
        {
            Ui.TitleBar => Pick("#CADCD2", "#DED3BF", "#2B4046"),
            Ui.Sidebar => Pick("#BDCEC4", "#D2C6B3", "#23363C"),
            "CancelledTask" => Pick("#758382", "#8D847A", "#9AA9AC"),
            Ui.Ground or "#F7FAFA" or "#F4F8F7" => Pick("#C7D6CF", "#DCD1BE", "#293B41"),
            "#FFFFFF" => Pick("#D8E2DA", "#E8DFCD", "#32474D"),
            "#F7FAF9" or "#F6F9F9" or "#F3F8F7" or "#F5F7F9" or "#F6FAF9"
                => Pick("#CEDCD2", "#E1D7C5", "#2B4047"),
            "Field" => Pick("#DFEAE1", "#EBE3D3", "#243A40"),
            Ui.Line or "#DFE7E8" or "#DFE9E5" or "#DFEAE5" or "#D6E3DD" or "#D7E4E0" or "#E7EEEE"
                => Pick("#A0B5A9", "#BAAE99", "#536B70"),
            "#CADAD4" or "#C7DDD5" or "#CBD8DE" or "#D6E1E3" or "#CFDBDB"
                => Pick("#8CA698", "#AB9C85", "#647F83"),
            "FieldBorder" => Pick("#5A7466", "#7D694F", "#799497"),
            "#99ACB6" or "#A2B4BE" or "#A5B7BF" or "#96AAA7" or "Thumb"
                => Pick("#5B7568", "#7D694F", "#88A2A4"),

            Ui.Ink or "#202831" => Pick("#142923", "#302B23", "#E2EEEA"),
            Ui.Secondary or "#53606F" or "#526674" => Pick("#2B423B", "#483F33", "#CDDDDB"),
            Ui.Muted or "#839692" => Pick("#344942", "#514639", "#BED3D1"),
            Ui.Emerald or "#087762" or "#347763" or "#075D4C" or "#135848"
                => Pick("#054B3C", "#394C2B", "#A6EAD3"),
            "Primary" => Pick("#155F4E", "#455934", "#91D3BD"),
            "OnPrimary" => Pick("#EAF4ED", "#F5EEDD", "#102F2C"),
            "#089B7C" or "#2EA985" or "#A3D9C7" or "Focus"
                => Pick("#066755", "#445E2B", "#8DE6C9"),
            "Highlight" => Pick("#417D6D", "#748442", "#94D2B9"),
            "#C8EFE0" => Pick("#A3CAB8", "#BFCBAE", "#335556"),
            Ui.Selected or "#DEF1EA" or "#DFF4EC" or "#EAF7F1"
                => Pick("#ADCFBD", "#C4CFB2", "#345657"),
            "#EEF8F4" or "#F1F9F6" or "#EDF9F4" or "#EFF9F5" or "#F0F8F5" or "#EEFBF6" or "Hover"
                => Pick("#BEDACB", "#CED8BB", "#3C5456"),
            "#EDF2F2" or "#EDF3F2" or "#EFF4F3" or "#EFF4F4" or "#F0F4F3" or "#F0F6F5" or "#F1F5F4"
                => Pick("#C3D4CC", "#D6CEBE", "#3E545A"),

            "#335FCE" or "#345FC6" or "#385FD4" or "#3969D3" or "#3B63CE"
                => Pick("#244676", "#27486D", "#B0D4FF"),
            "#EAF0FF" or "#EBF0FF" => Pick("#C2D3E3", "#C9D4DB", "#374E66"),
            "#6C4DBB" or "#6D50BD" or "#7051C8" or "#7157C1" => Pick("#523879", "#553C70", "#DAC3FA"),
            "#F0EBFF" or "#F0EDFF" or "#F1ECFF" or "#F2EDFF" => Pick("#D1CCDF", "#DBD2DC", "#50445F"),
            "#814911" or "#985615" or "#986023" or "#A9580C" or "#AF601B" or "#CA7629"
                => Pick("#6D3B09", "#673C0E", "#F7D297"),
            "#FFF1DC" or "#FFF2DD" or "#FFF2DF" or "#FFF5E4" => Pick("#E3D4B4", "#E6D2A8", "#594A37"),
            "#A54538" or "#BE4037" or "#BF4A42" => Pick("#7F3026", "#7B3226", "#FFC3B5"),
            "#FCEBE7" or "#FDEEEB" or "#FFEEEA" => Pick("#E5C8BE", "#E5C7B7", "#604344"),

            "HoverTint" => Pick("#12045340", "#124D5523", "#0E90DFC6"),
            "PressTint" => Pick("#23045340", "#234D5523", "#2090DFC6"),
            "#271A5246" => Pick("#5912221C", "#592F281D", "#70101B21"),
            "#22089B7C" => Pick("#33165F4D", "#33475831", "#399DE9D2"),
            "#0A2B4355" => Pick("#13223731", "#153A3020", "#290B181B"),
            _ => key
        };
        return (Color)ColorConverter.ConvertFromString(color);
    }

    internal SolidColorBrush Sample(string key) => new(Resolve(key));
}
