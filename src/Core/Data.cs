// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

public sealed record OfficerInfo(string Name, string Role)
{
    public string LastName => Name[(Name.LastIndexOf(' ') + 1)..];
}

public sealed record GlyphInfo(string Shape, string Color, Meaning Truth);

public sealed record SiteInfo(
    string Name, int Cost, int Risk, bool Close, Fact? Fact, Glyph[] Phrase, string Context);

public sealed record Proposal(
    Officer By, string Title, string Info, string Risk, string Text,
    Officer Objector, string Objection, decimal ExposureFactor);

public sealed record Answer(Fact Fact, string Text);

/// <summary>The tables behind the briefing, the away work and the side panel.</summary>
public static class Data
{
    public static readonly IReadOnlyDictionary<Officer, OfficerInfo> Officers = new Dictionary<Officer, OfficerInfo>
    {
        [Officer.Ilsk] = new("Dr. Ama Ilsk", "Mission Director"),
        [Officer.Vance] = new("Cmdr. Teodora Vance", "First Officer"),
        [Officer.Oduya] = new("Lt. Cmdr. Mattias Oduya", "Engineering"),
        [Officer.Calder] = new("Lt. Yusra Calder", "Tactical"),
        [Officer.Arvo] = new("Dr. Pell Arvo", "Medicine"),
        [Officer.Desmet] = new("Kiran Desmet", "Contact specialist"),
    };

    public static readonly IReadOnlyDictionary<Clue, string> Clues = new Dictionary<Clue, string>
    {
        [Clue.Turbulence] = "Slight turbulence on the approach current, within tolerance",
        [Clue.Drive] = "The wreck left the Aether violently; failure pattern unknown",
        [Clue.SlowMessage] = "The message to the Council took six times longer than normal",
        [Clue.Logs] = "The wreck's logs read like streams of navigation data",
        [Clue.Dropout] = "A current dropped out for an instant; logged as instrument error",
    };

    public static readonly IReadOnlyDictionary<Glyph, GlyphInfo> Glyphs = new Dictionary<Glyph, GlyphInfo>
    {
        [Glyph.A] = new("diamond", "#e5a55a", Meaning.Star),
        [Glyph.B] = new("circle", "#5fd0c4", Meaning.Share),
        [Glyph.C] = new("triangle", "#a98be8", Meaning.Hidden),
        [Glyph.D] = new("square", "#d9e2ee", Meaning.City),
    };

    public static readonly IReadOnlyDictionary<Site, SiteInfo> Sites = new Dictionary<Site, SiteInfo>
    {
        [Site.Market] = new("Varo market", 40, 5, false, null, [Glyph.D, Glyph.B, Glyph.D],
            "Traders from two cities flash this as goods change hands."),
        [Site.Rooftop] = new("Varo rooftops at dusk", 30, 3, false, null, [Glyph.A, Glyph.A, Glyph.D],
            "Children point at the sky, then down at their own city."),
        [Site.Plaza] = new("The Chorus plaza in Sael", 60, 20, true, Fact.FallenStar, [Glyph.A, Glyph.C, Glyph.D],
            "A Sael elder gestures toward Ithren's towers. The crowd dims its skin in disapproval."),
        [Site.Envoy] = new("Shadow an Ithren official", 50, 25, true, Fact.Medicine, [Glyph.C, Glyph.B],
            "An Ithren official, skin darkened, passes a sealed case to another. Inside are vials that are not Seliri-made."),
    };

    public static readonly IReadOnlyDictionary<Plan, Proposal> Proposals = new Dictionary<Plan, Proposal>
    {
        [Plan.Orbit] = new(Officer.Ilsk, "Watch from orbit only", "Low", "None",
            "Telescopes and passive sensors. We learn what we can without setting foot on Selir.",
            Officer.Desmet, "We'll learn their sky, not their minds.", 0m),
        [Plan.Away] = new(Officer.Desmet, "A small team in the cities", "High", "High",
            "Two of us, disguised, in Varo and Sael. Their language lives in light; you have to stand in it.",
            Officer.Ilsk, "One glimpse and we've made first contact by accident.", 1.2m),
        [Plan.Strict] = new(Officer.Vance, "Away team with hard extraction rules", "Medium", "Medium",
            "Same team, but with a fixed exposure limit. Cross it and we pull them out, no debate.",
            Officer.Desmet, "Rules won't help if we don't understand what we're seeing.", 0.8m),
        [Plan.Drones] = new(Officer.Oduya, "Sensor drones in the cities", "Medium", "Low",
            "Palm-sized drones with light sensors. Nobody's life at risk if one is spotted.",
            Officer.Calder, "Drones get found. Then they look for whoever sent them.", 0.6m),
    };

    public static readonly IReadOnlyDictionary<Officer, Answer> Answers = new Dictionary<Officer, Answer>
    {
        [Officer.Ilsk] = new(Fact.Charter, "Charter, Article Four: no contact with a people who have not reached the Aether by their own means. The Seliri have not."),
        [Officer.Desmet] = new(Fact.LightSpeech, "Their radio carries routine traffic. The meaning is in modulated light. That's the language we need."),
        [Officer.Oduya] = new(Fact.Turbulence2, "The approach current was a bit choppy last night. Within tolerance. Probably nothing."),
        [Officer.Vance] = new(Fact.Rules, "If we go down there, I want a hard exposure limit and an extraction trigger the team can't argue with."),
        [Officer.Calder] = new(Fact.WreckHint, "Something reflective on the outer moon, Orr. Metallic. Not natural, and not Seliri."),
    };
}
