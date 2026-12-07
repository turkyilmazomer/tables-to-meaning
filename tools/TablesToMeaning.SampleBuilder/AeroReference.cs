using System.Text.Json;

namespace TablesToMeaning.SampleBuilder;

/// <summary>Input for the aero seeder (samples/aero/source/reference-data.json).</summary>
internal sealed record AeroReference(
    int Seed,
    string FirstDate,
    int Days,
    CrewMix CrewPerAirline,
    LegCrew CrewPerLeg,
    BlockRanges BlockMinutes,
    double[] LoadFactor,
    double OnTimeShare,
    int MaxDelayMinutes,
    string[] DelayCodes,
    WeightedStatus[] AircraftStatus,
    int[] DeliveryYears,
    CodeDescription[] Ranks,
    AirlineSpec[] Airlines,
    StationSpec[] Stations,
    AircraftTypeSpec[] AircraftTypes,
    Dictionary<string, NameList> Names)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static AeroReference Load(string path) =>
        JsonSerializer.Deserialize<AeroReference>(File.ReadAllText(path), Json)
            ?? throw new InvalidOperationException($"Could not read {path}.");
}

internal sealed record CrewMix(int ChiefPilot, int ChiefPurser, int Captains, int FirstOfficers, int CabinChiefs, int CabinAttendants);

internal sealed record LegCrew(int Captains, int FirstOfficers, int Cabin);

internal sealed record BlockRanges(int[] Domestic, int[] International);

internal sealed record WeightedStatus(string Code, string Description, int Weight);

internal sealed record CodeDescription(string Code, string Description);

internal sealed record AirlineSpec(string Code, string Icao, string Name, string Country, string[] Hubs, int Aircraft, int Flights, string[] Types, string Prefix, int Suffix);

internal sealed record StationSpec(string Code, string Icao, string Name, string City, string Country, int UtcOffsetMinutes);

internal sealed record AircraftTypeSpec(string Code, string Manufacturer, int Seats, int MtowKg);

internal sealed record NameList(string[] First, string[] Last);
