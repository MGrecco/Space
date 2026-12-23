// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using Godot;

namespace FirstLight.Game;

/// <summary>Colors, fonts and the small building blocks every screen uses.</summary>
public static class Ui
{
    public static readonly Color Abyss = new("#0a1120"), Hull = new("#111b2e"), Line = new("#2b3c5c"),
        Ink = new("#e3e9f3"), Dim = new("#93a1b9"), Current = new("#5fd0c4"),
        Twilight = new("#e5a55a"), Alarm = new("#e5675c");

    // Fonts already on the player's machine; Godot's own is used if none is.
    private static readonly Font Serif = new SystemFont { FontNames = ["Georgia", "Times New Roman"] };
    private static readonly Font SerifItalic = new SystemFont { FontNames = ["Georgia", "Times New Roman"], FontItalic = true };
    private static readonly Font Mono = new SystemFont { FontNames = ["Menlo", "Consolas", "monospace"] };
    private static readonly Font Bold = new FontVariation { BaseFont = ThemeDB.FallbackFont, VariationEmbolden = 0.6f };

    public static Theme Theme()
    {
        var theme = new Theme { DefaultFontSize = 16 };
        theme.SetColor("font_color", "Label", Ink);
        foreach (var type in new[] { "Button", "OptionButton" })
        {
            theme.SetStylebox("normal", type, Box(Hull, Line, 12, 7));
            theme.SetStylebox("hover", type, Box(new("#17263f"), Current, 12, 7));
            theme.SetStylebox("pressed", type, Box(new("#1d3350"), Current, 12, 7));
            theme.SetStylebox("disabled", type, Box(new Color(Hull, 0.5f), new Color(Line, 0.4f), 12, 7));
            theme.SetStylebox("focus", type, Box(Colors.Transparent, Current, 12, 7));
            theme.SetColor("font_color", type, Ink);
            theme.SetColor("font_disabled_color", type, new Color(Dim, 0.55f));
        }
        return theme;
    }

    public static StyleBoxFlat Box(Color fill, Color border, int sides = 14, int ends = 12)
    {
        var box = new StyleBoxFlat
        {
            BgColor = fill, BorderColor = border,
            ContentMarginLeft = sides, ContentMarginRight = sides, ContentMarginTop = ends, ContentMarginBottom = ends
        };
        box.SetBorderWidthAll(1);
        box.SetCornerRadiusAll(4);
        return box;
    }

    // ---- Text ----

    public static Label Text(string text, Color? color = null, int size = 16)
    {
        var label = new Label
        {
            Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, MouseFilter = Control.MouseFilterEnum.Ignore
        };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color ?? Ink);
        return label;
    }

    public static Label Heading(string text, int size = 36) => WithFont(Text(text, size: size), Serif);
    public static Label Journal(string text, int size = 19) => WithFont(Text(text, size: size), SerifItalic);
    public static Label Strong(string text, Color? color = null, int size = 16) => WithFont(Text(text, color, size), Bold);
    public static Label Small(string text, Color? color = null) => WithFont(Text(text, color ?? Dim, 13), Mono);
    public static Label Section(string text) => Small(text.ToUpperInvariant());

    /// <summary>A label that sits in a row and takes only the room it needs.</summary>
    public static Label Inline(Label label)
    {
        label.AutowrapMode = TextServer.AutowrapMode.Off;
        label.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        return label;
    }

    private static Label WithFont(Label label, Font font)
    {
        label.AddThemeFontOverride("font", font);
        return label;
    }

    // ---- Layout ----

    public static VBoxContainer Column(int gap = 10, params Control[] children) => Fill(new VBoxContainer(), gap, children);
    public static HBoxContainer Row(int gap = 10, params Control[] children) => Fill(new HBoxContainer(), gap, children);

    private static T Fill<T>(T box, int gap, Control[] children) where T : BoxContainer
    {
        box.AddThemeConstantOverride("separation", gap);
        box.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        foreach (var child in children) box.AddChild(child);
        return box;
    }

    public static GridContainer Grid(int columns, IEnumerable<Control> children)
    {
        var grid = new GridContainer { Columns = columns, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        grid.AddThemeConstantOverride("h_separation", 10);
        grid.AddThemeConstantOverride("v_separation", 10);
        foreach (var child in children) grid.AddChild(child);
        return grid;
    }

    public static PanelContainer Panel(Control content, Color? border = null, float opacity = 0.9f)
    {
        var panel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        panel.AddThemeStyleboxOverride("panel", Box(new Color(Hull, opacity), border ?? Line));
        panel.AddChild(content);
        return panel;
    }

    public static ScrollContainer Scroll(Control content)
    {
        var scroll = new ScrollContainer
        {
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill
        };
        // Keeps text clear of the scroll bar.
        var margin = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        margin.AddThemeConstantOverride("margin_right", 12);
        margin.AddChild(content);
        scroll.AddChild(margin);
        return scroll;
    }

    public static void Clear(Node parent)
    {
        foreach (var child in parent.GetChildren())
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }

    // ---- Larger pieces ----

    /// <summary>Someone speaking: their name, then their words.</summary>
    public static Control Voice(string who, string text, Color? color = null, int size = 16)
    {
        var accent = color ?? Current;
        var panel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        var bar = new StyleBoxFlat { BgColor = Colors.Transparent, BorderColor = new Color(accent, 0.7f), BorderWidthLeft = 2, ContentMarginLeft = 12 };
        panel.AddThemeStyleboxOverride("panel", bar);
        panel.AddChild(Column(1, Small(who, accent), Text(text, size: size)));
        return panel;
    }

    public static Button Plain(string text, Action press, bool disabled = false)
    {
        var button = new Button { Text = text, Disabled = disabled };
        button.Pressed += press;
        return button;
    }

    /// <summary>A labeled bar from 0 to 100.</summary>
    public static Control Meter(string label, string note, double value, Color color)
    {
        var bar = new ProgressBar { Value = value, ShowPercentage = false, CustomMinimumSize = new(0, 5) };
        bar.AddThemeStyleboxOverride("background", Bar(Line));
        bar.AddThemeStyleboxOverride("fill", Bar(color));
        var name = Inline(Text(label, size: 14));
        var detail = Text(note, Dim, 12);
        detail.AutowrapMode = TextServer.AutowrapMode.Off;
        return Column(2, Row(8, name, detail, Inline(Small(Mathf.RoundToInt(value).ToString()))), bar);

        static StyleBoxFlat Bar(Color fill)
        {
            var box = new StyleBoxFlat { BgColor = fill };
            box.SetCornerRadiusAll(2);
            return box;
        }
    }
}
