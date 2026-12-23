// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

using System.Text.Json.Serialization;

namespace FirstLight.Core;

/// <summary>
/// A request to change the game state. Every change goes through a command, so
/// that a recorded list of commands can rebuild a game exactly. The names below
/// are the ones used in saved command logs.
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(SetOrder), "SET_ORDER")]
[JsonDerivedType(typeof(BeginWatch), "BEGIN_WATCH")]
[JsonDerivedType(typeof(ToBriefing), "TO_BRIEFING")]
[JsonDerivedType(typeof(Ask), "ASK")]
[JsonDerivedType(typeof(ChooseProposal), "CHOOSE_PROPOSAL")]
[JsonDerivedType(typeof(Observe), "OBSERVE")]
[JsonDerivedType(typeof(Guess), "GUESS")]
[JsonDerivedType(typeof(Check), "CHECK")]
[JsonDerivedType(typeof(LeaveAway), "LEAVE_AWAY")]
[JsonDerivedType(typeof(Power), "POWER")]
[JsonDerivedType(typeof(Tick), "TICK")]
[JsonDerivedType(typeof(Hail), "HAIL")]
[JsonDerivedType(typeof(SetPosture), "POSTURE")]
[JsonDerivedType(typeof(RespectHold), "RESPECT_HOLD")]
[JsonDerivedType(typeof(OverrideHold), "OVERRIDE_HOLD")]
[JsonDerivedType(typeof(Decide), "DECIDE")]
[JsonDerivedType(typeof(Execute), "EXEC")]
[JsonDerivedType(typeof(ToTag), "TO_TAG")]
public interface ICommand;

public sealed record SetOrder(StandingOrder Value) : ICommand;
public sealed record BeginWatch : ICommand;
public sealed record ToBriefing : ICommand;
public sealed record Ask(Officer Who) : ICommand;
public sealed record ChooseProposal(Plan Plan) : ICommand;
public sealed record Observe(Site Site) : ICommand;

/// <summary>Proposes a meaning for a glyph; no meaning clears the guess.</summary>
public sealed record Guess(Glyph Glyph, Meaning? Meaning) : ICommand;

/// <summary>Tests the hypothesis board: right guesses lock, wrong ones clear.</summary>
public sealed record Check : ICommand;
public sealed record LeaveAway : ICommand;
public sealed record Power(ShipSystem System, int Change) : ICommand;

/// <summary>Advances the standoff by one step. Nothing else moves its time.</summary>
public sealed record Tick : ICommand;
public sealed record Hail(HailTone Tone) : ICommand;

/// <summary>1 moves between the ships, 2 issues a warning, 3 fires.</summary>
public sealed record SetPosture(int Level) : ICommand;
public sealed record RespectHold : ICommand;
public sealed record OverrideHold : ICommand;
public sealed record Decide(Approach Approach) : ICommand;
public sealed record Execute(Execution Choice) : ICommand;
public sealed record ToTag : ICommand;
