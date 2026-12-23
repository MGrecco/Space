// This Source Code Form is subject to the terms of the Mozilla Public
// License, v. 2.0. If a copy of the MPL was not distributed with this
// file, You can obtain one at https://mozilla.org/MPL/2.0/.

namespace FirstLight.Core;

public enum Scene { Orders, Watch, Briefing, Away, Standoff, Execute, Resolution, Tag }

public enum Officer { Ilsk, Vance, Oduya, Calder, Arvo, Desmet }

/// <summary>The choices a captain can write into the standing orders.</summary>
public enum StandingOrder { Wake, Log, Hail, Shields, LongRange, Survey }

/// <summary>The unexplained readings, in the order the side panel lists them.</summary>
public enum Clue { Turbulence, Drive, SlowMessage, Logs, Dropout }

public enum Fact { Charter, LightSpeech, Turbulence2, Rules, WreckHint, FallenStar, Medicine, SecretDeal }

public enum Glyph { A, B, C, D }

public enum Meaning { Star, Share, Hidden, City, Water, Night }

public enum Site { Market, Rooftop, Plaza, Envoy }

/// <summary>How the ship observes Selir, chosen at the briefing.</summary>
public enum Plan { Orbit, Away, Strict, Drones }

public enum ShipSystem { Shields, Sensors, Comms, Tactical }

public enum HailTone { Courteous, Purpose, Claim, Accord }

/// <summary>How the captain resolves the standoff.</summary>
public enum Approach { Hidden, Sanctioned, Expose, Accord, Force }

/// <summary>How the chosen approach is carried out.</summary>
public enum Execution
{
    Scan, Watch, Chorus, Ithren, Open, Evidence, Neither, Shared, Withdraw, Disable, Return, Retreat
}

public enum EventKind { Normal, Alert, Auric }
