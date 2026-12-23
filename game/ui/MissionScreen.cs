// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using FirstLight.Core;
using Godot;

namespace FirstLight.Game;

/// <summary>The opening screen: the missions there are, and the briefing and
/// standing orders of the one chosen. A mission file that cannot be used is listed
/// too, with everything that is wrong with it.</summary>
public partial class MissionScreen : MarginContainer
{
    /// <summary>Begins a mission, or with none, the practice range.</summary>
    public delegate void Beginning(Mission? mission, IReadOnlyDictionary<string, ShipPackage>? packages, IReadOnlyDictionary<string, string>? orders);

    private readonly Beginning begin;
    private readonly PanelContainer page = Ui.Panel(new Control(), opacity: 0.82f);
    private readonly List<(Tile Tile, string Name)> list = [];

    public MissionScreen(string? open, Beginning begin)
    {
        this.begin = begin;
        MouseFilter = MouseFilterEnum.Ignore;
        foreach (var side in new[] { "left", "right", "top", "bottom" }) AddThemeConstantOverride($"margin_{side}", 56);
        var missions = Ui.Column(8, Ui.Heading("First Light", 58), Ui.Text("Choose a mission.", Ui.Dim, 16));
        missions.CustomMinimumSize = new(430, 0);
        Directory.CreateDirectory(ShipLoader.MissionFolders()[0]); // so that there is a place to put one's own
        foreach (var file in MissionFile.List(ShipLoader.MissionFolders()))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            try
            {
                var (mission, packages) = MissionFile.Load(file, ShipLoader.Folders());
                Add(name, mission.Title, Ui.Current, () => Briefing(mission, packages));
            }
            catch (Exception e) when (e is ContentException or IOException or UnauthorizedAccessException)
            {
                Add(name, $"{name}.json has mistakes", Ui.Alarm, () => Mistakes(file, e));
            }
        }
        Add("", "Practice range", Ui.Twilight, Practice);
        missions.AddChild(Ui.Text($"Your own missions go in\n{ShipLoader.MissionFolders()[0]}", Ui.Dim, 12));
        page.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        page.Visible = false;
        var gap = new Control { CustomMinimumSize = new(40, 0), MouseFilter = MouseFilterEnum.Ignore };
        var row = Ui.Row(0, missions, gap, page);
        missions.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        AddChild(row);
        if (open is not null) Open(open);

        void Add(string name, string title, Color color, Action show)
        {
            var tile = new Tile(title.ToUpperInvariant(), color, () => { Open(name); }, height: 54) { SizeFlagsVertical = SizeFlags.ShrinkBegin };
            pages[name] = show;
            list.Add((tile, name));
            missions.AddChild(tile);
        }
    }

    private readonly Dictionary<string, Action> pages = [];

    private void Open(string name)
    {
        if (!pages.TryGetValue(name, out var show)) return;
        foreach (var (tile, its) in list) tile.Show(its == name);
        show();
    }

    private void Show(Control content, params Tile[] buttons)
    {
        Ui.Clear(page);
        page.Visible = true;
        var scroll = Ui.Scroll(content);
        scroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        page.AddChild(Ui.Column(16, [scroll, Ui.Row(10, [.. buttons])]));
    }

    private void Briefing(Mission mission, IReadOnlyDictionary<string, ShipPackage> packages)
    {
        var text = Ui.Column(16, Ui.Heading(mission.Title, 40));
        if (mission.Author != "") text.AddChild(Ui.Small($"By {mission.Author}"));
        text.AddChild(Ui.Journal(mission.Summary));
        foreach (var line in mission.Briefing ?? []) text.AddChild(Ui.Voice(line.Who, line.Text, Ui.Current, 17));
        var orders = new Dictionary<string, string>();
        if (mission.StandingOrders is { Count: > 0 }) text.AddChild(Ui.Section("Your standing orders"));
        foreach (var order in mission.StandingOrders ?? [])
        {
            orders[order.Id] = order.Options[0].Id;
            var note = Ui.Text(order.Options[0].Note, Ui.Dim, 14);
            var tiles = order.Options.Select(option => (option, new Tile(option.Words.ToUpperInvariant(), Ui.Twilight, () => { }, height: 42))).ToList();
            foreach (var (option, tile) in tiles) tile.Pressed += () => { orders[order.Id] = option.Id; note.Text = option.Note; Light(); };
            Light();
            text.AddChild(Ui.Column(6, Ui.Text(order.Question, size: 16), Ui.Row(8, [.. tiles.Select(t => (Control)t.Item2)]), note));
            void Light() { foreach (var (option, tile) in tiles) tile.Show(orders[order.Id] == option.Id); }
        }
        Show(text, new Tile("BEGIN", Ui.Current, () =>
        {
            try { foreach (var package in packages.Values) Cast.Checked(package); }
            catch (ContentException e) { Mistakes(mission.Id, e); return; }
            begin(mission, packages, orders);
        }, height: 54));
    }

    private void Practice() => Show(Ui.Column(16, Ui.Heading("Practice range", 40),
        Ui.Journal("Any two ships, a moon and a wreck, with nothing at stake."),
        Ui.Text("Fly and fight any ship that is installed, choose the captain you face, and tell the other ship what to do. It is all under PRACTICE.", size: 17)),
        new Tile("BEGIN", Ui.Current, () => begin(null, null, null), height: 54));

    private void Mistakes(string file, Exception problem)
    {
        var text = Ui.Column(12, Ui.Heading("This mission cannot be played yet", 34), Ui.Small(file));
        foreach (var line in (problem as ContentException)?.Problems ?? [problem.Message]) text.AddChild(Ui.Text(line, Ui.Alarm, 16));
        if (problem is ContentException) text.AddChild(Ui.Text(problem.Message.Split(": ")[0], Ui.Dim, 14));
        text.AddChild(Ui.Text("docs/MISSION-FORMAT.md explains every setting. Correct the file and open it again.", Ui.Dim, 14));
        Show(text, new Tile("LOOK AGAIN", Ui.Twilight, () => GetTree().ReloadCurrentScene(), height: 54));
    }
}
