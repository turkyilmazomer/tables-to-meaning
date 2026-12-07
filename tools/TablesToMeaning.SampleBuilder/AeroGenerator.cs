using System.Globalization;

namespace TablesToMeaning.SampleBuilder;

/// <summary>
/// Generates the aero rows from the reference data with a seeded <see cref="Random"/> (deterministic across runs and
/// .NET versions). Tables have primary keys but no foreign keys; references must be inferred.
/// </summary>
internal sealed class AeroGenerator(AeroReference reference)
{
    private const int FirstEmployeeNumber = 10001;
    private const int FlightNumberMin = 1000;
    private const int FlightNumberMax = 3000;
    private const int MinutesPerDay = 24 * 60;
    private const int FirstDepartureMinute = 5 * 60;
    private const int DepartureStepMinutes = 5;
    private const int ArrivalJitterMinutes = 10;
    private const string DomesticCountry = "TR";
    private const string TimeFormat = "yyyy-MM-dd HH:mm";
    private const int AlphabetLength = 26;

    private readonly Random _random = new(reference.Seed);

    public Dictionary<string, List<object?[]>> Rows { get; } = new(StringComparer.Ordinal);

    public void Generate()
    {
        Rows["ARL"] = [.. reference.Airlines.Select(airline => Row(airline.Code, airline.Icao, airline.Name, airline.Country))];
        Rows["STN"] = [.. reference.Stations.Select(station => Row(station.Code, station.Icao, station.Name, station.City, station.Country, station.UtcOffsetMinutes))];
        Rows["ACT_TYP"] = [.. reference.AircraftTypes.Select(type => Row(type.Code, type.Manufacturer, type.Seats, type.MtowKg))];
        Rows["ACT_STS"] = [.. reference.AircraftStatus.Select(status => Row(status.Code, status.Description))];
        Rows["RNK"] = [.. reference.Ranks.Select(rank => Row(rank.Code, rank.Description))];

        var aircraft = GenerateAircraft();
        var flights = GenerateFlights();
        var crew = GenerateCrew();
        GenerateLegsAndAssignments(aircraft, flights, crew);
    }

    private List<Aircraft> GenerateAircraft()
    {
        var used = new HashSet<string>(StringComparer.Ordinal);
        var aircraft = new List<Aircraft>();
        foreach (var airline in reference.Airlines)
        {
            for (var index = 0; index < airline.Aircraft; index++)
            {
                string registration;
                do
                {
                    registration = airline.Prefix + Letters(airline.Suffix);
                }
                while (!used.Add(registration));

                var type = Pick(airline.Types);
                var status = WeightedStatus();
                var year = _random.Next(reference.DeliveryYears[0], reference.DeliveryYears[1] + 1);
                var delivered = new DateOnly(year, 1, 1).AddDays(_random.Next(0, DaysInYear(year)));
                aircraft.Add(new Aircraft(registration, airline.Code, type, status));
                Rows.GetOrAdd("ACT").Add(Row(registration, type, airline.Code, status, delivered.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
            }
        }

        return aircraft;
    }

    private List<Flight> GenerateFlights()
    {
        var flights = new List<Flight>();
        foreach (var airline in reference.Airlines)
        {
            var numbers = new HashSet<int>();
            for (var index = 0; index < airline.Flights; index++)
            {
                int number;
                do
                {
                    number = _random.Next(FlightNumberMin, FlightNumberMax);
                }
                while (!numbers.Add(number));

                var hub = Pick(airline.Hubs);
                var hubCity = Station(hub).City;
                var other = Pick(reference.Stations.Where(station => station.City != hubCity).ToArray()).Code;
                var outbound = _random.Next(2) == 0;
                var (departure, arrival) = outbound ? (hub, other) : (other, hub);
                var domestic = Station(departure).Country == DomesticCountry && Station(arrival).Country == DomesticCountry;
                var range = domestic ? reference.BlockMinutes.Domestic : reference.BlockMinutes.International;
                var block = _random.Next(range[0], range[1] + 1);
                var departureMinute = FirstDepartureMinute + (DepartureStepMinutes * _random.Next(0, (MinutesPerDay - FirstDepartureMinute) / DepartureStepMinutes));
                var flight = new Flight(airline.Code + number.ToString(CultureInfo.InvariantCulture), airline.Code, departure, arrival, departureMinute, block);
                flights.Add(flight);
                Rows.GetOrAdd("FLT").Add(Row(flight.Number, airline.Code, departure, arrival, Clock(departureMinute), block));
            }
        }

        return flights;
    }

    private List<CrewMember> GenerateCrew()
    {
        var crew = new List<CrewMember>();
        var next = FirstEmployeeNumber;
        foreach (var airline in reference.Airlines)
        {
            var mix = reference.CrewPerAirline;
            var chiefPilots = AddCrew(crew, airline, "CPT", mix.ChiefPilot, _ => null, ref next);
            var chiefPursers = AddCrew(crew, airline, "SP", mix.ChiefPurser, _ => null, ref next);
            var captains = AddCrew(crew, airline, "CPT", mix.Captains, _ => Pick(chiefPilots).Number, ref next);
            AddCrew(crew, airline, "FO", mix.FirstOfficers, _ => Pick(captains).Number, ref next);
            var cabinChiefs = AddCrew(crew, airline, "CC", mix.CabinChiefs, _ => Pick(chiefPursers).Number, ref next);
            AddCrew(crew, airline, "CA", mix.CabinAttendants, _ => Pick(cabinChiefs).Number, ref next);
        }

        return crew;
    }

    private CrewMember[] AddCrew(List<CrewMember> crew, AirlineSpec airline, string rank, int count, Func<int, int?> supervisor, ref int next)
    {
        var names = reference.Names[airline.Country];
        var added = new CrewMember[count];
        for (var index = 0; index < count; index++)
        {
            var member = new CrewMember(next++, airline.Code, rank);
            added[index] = member;
            crew.Add(member);
            var name = Pick(names.First) + " " + Pick(names.Last);
            Rows.GetOrAdd("CRW_MBR").Add(Row(member.Number, name, rank, airline.Code, Pick(airline.Hubs), supervisor(index)));
        }

        return added;
    }

    private void GenerateLegsAndAssignments(List<Aircraft> aircraft, List<Flight> flights, List<CrewMember> crew)
    {
        var firstDate = DateOnly.ParseExact(reference.FirstDate, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var legId = 0;
        for (var day = 0; day < reference.Days; day++)
        {
            var date = firstDate.AddDays(day);
            foreach (var flight in flights)
            {
                legId++;
                var plane = Pick(aircraft.Where(candidate => candidate.Airline == flight.Airline && candidate.Status == "ACT").ToArray());
                var delay = _random.NextDouble() < reference.OnTimeShare ? 0 : 1 + (int)(reference.MaxDelayMinutes * Math.Pow(_random.NextDouble(), 2));
                var delayCode = delay == 0 ? null : Pick(reference.DelayCodes);
                var scheduledUtc = date.ToDateTime(TimeOnly.MinValue).AddMinutes(flight.DepartureMinute - Station(flight.Departure).UtcOffsetMinutes);
                var departed = scheduledUtc.AddMinutes(delay);
                var arrived = departed.AddMinutes(flight.BlockMinutes + _random.Next(-ArrivalJitterMinutes, ArrivalJitterMinutes + 1));
                var seats = reference.AircraftTypes.Single(type => type.Code == plane.Type).Seats;
                var passengers = (int)(seats * (reference.LoadFactor[0] + ((reference.LoadFactor[1] - reference.LoadFactor[0]) * _random.NextDouble())));
                Rows.GetOrAdd("FLT_LEG").Add(Row(
                    legId,
                    flight.Number,
                    date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    plane.Registration,
                    departed.ToString(TimeFormat, CultureInfo.InvariantCulture),
                    arrived.ToString(TimeFormat, CultureInfo.InvariantCulture),
                    delay,
                    delayCode,
                    passengers));
                AssignCrew(legId, flight.Airline, crew);
            }
        }
    }

    private void AssignCrew(int legId, string airline, List<CrewMember> crew)
    {
        var airlineCrew = crew.Where(member => member.Airline == airline).ToList();
        var perLeg = reference.CrewPerLeg;
        var chosen = new List<int>();
        chosen.AddRange(Distinct(airlineCrew.Where(member => member.Rank == "CPT"), perLeg.Captains));
        chosen.AddRange(Distinct(airlineCrew.Where(member => member.Rank == "FO"), perLeg.FirstOfficers));
        chosen.AddRange(Distinct(airlineCrew.Where(member => member.Rank is "SP" or "CC" or "CA"), perLeg.Cabin));
        foreach (var employee in chosen)
        {
            Rows.GetOrAdd("CRW_ASG").Add(Row(legId, employee));
        }
    }

    private IEnumerable<int> Distinct(IEnumerable<CrewMember> candidates, int count)
    {
        var pool = candidates.Select(member => member.Number).ToList();
        for (var index = 0; index < count; index++)
        {
            var pick = pool[_random.Next(pool.Count)];
            pool.Remove(pick);
            yield return pick;
        }
    }

    private string WeightedStatus()
    {
        var roll = _random.Next(reference.AircraftStatus.Sum(status => status.Weight));
        foreach (var status in reference.AircraftStatus)
        {
            if (roll < status.Weight)
            {
                return status.Code;
            }

            roll -= status.Weight;
        }

        return reference.AircraftStatus[0].Code;
    }

    private StationSpec Station(string code) => reference.Stations.Single(station => station.Code == code);

    private T Pick<T>(IReadOnlyList<T> items) => items[_random.Next(items.Count)];

    private string Letters(int count) => string.Concat(Enumerable.Range(0, count).Select(_ => (char)('A' + _random.Next(AlphabetLength))));

    private static int DaysInYear(int year) => new DateOnly(year, 12, 31).DayOfYear;

    private static string Clock(int minuteOfDay) => TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(minuteOfDay)).ToString("HH:mm", CultureInfo.InvariantCulture);

    private static object?[] Row(params object?[] values) => values;

    private sealed record Aircraft(string Registration, string Airline, string Type, string Status);

    private sealed record Flight(string Number, string Airline, string Departure, string Arrival, int DepartureMinute, int BlockMinutes);

    private sealed record CrewMember(int Number, string Airline, string Rank);
}

internal static class RowDictionaryExtensions
{
    public static List<object?[]> GetOrAdd(this Dictionary<string, List<object?[]>> rows, string table)
    {
        if (!rows.TryGetValue(table, out var list))
        {
            list = [];
            rows[table] = list;
        }

        return list;
    }
}
