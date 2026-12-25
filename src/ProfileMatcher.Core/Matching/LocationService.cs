using System.Text.RegularExpressions;
using ProfileMatcher.Core.Models;
using ProfileMatcher.Core.Parsing;

namespace ProfileMatcher.Core.Matching;

/// <summary>
/// Finds the district named in an address and the straight-line distance between two districts.
/// Distances use district centres, so they are approximate and shorter than road distance.
/// </summary>
public static class LocationService
{
    private sealed record Place(string District, double Lat, double Lon, string[] Aliases);

    // District | lat | lon | aliases (towns that belong to it). Extend this list as new places appear.
    private static readonly Place[] Places =
    {
        P("Visakhapatnam", 17.69, 83.22, "Vizag", "Visakhapatnam", "Visakhapatnam", "Vishakhapatnam", "Visakhapatanam", "Gajuwaka", "Bheemunipatnam", "Madhurawada", "Anandapuram"),
        P("Anakapalli", 17.69, 83.00, "Anakapalli", "Anakapalle", "Chodavaram", "Narsipatnam", "Yelamanchili", "Elamanchili", "Valaparla", "Payakaraopeta", "Sabbavaram", "Parawada"),
        P("Vizianagaram", 18.11, 83.41, "Vizianagaram", "Vijayanagaram", "Bobbili", "Salur", "Parvathipuram", "Cheepurupalli"),
        P("Srikakulam", 18.30, 83.90, "Srikakulam", "Palasa", "Amadalavalasa", "Tekkali", "Ichchapuram", "Rajam"),
        P("Alluri Sitharama Raju", 18.08, 82.67, "Paderu", "Araku", "Rampachodavaram", "Alluri Sitharama Raju"),
        P("Kakinada", 16.99, 82.25, "Kakinada", "Pithapuram", "Samalkot", "Peddapuram", "Tuni"),
        P("East Godavari", 17.00, 81.78, "Rajahmundry", "Rajamahendravaram", "East Godavari", "Kovvur", "Nidadavole"),
        P("Konaseema", 16.58, 82.00, "Amalapuram", "Konaseema", "Ramachandrapuram", "Mandapeta"),
        P("West Godavari", 16.54, 81.52, "Bhimavaram", "West Godavari", "Tadepalligudem", "Tanuku", "Narsapur", "Palakollu"),
        P("Eluru", 16.71, 81.10, "Eluru", "Jangareddygudem", "Nuzvid"),
        P("Krishna", 16.17, 81.13, "Machilipatnam", "Krishna", "Gudivada", "Vuyyuru"),
        P("NTR", 16.51, 80.65, "Vijayawada", "NTR", "Nandigama", "Mylavaram", "Tiruvuru"),
        P("Guntur", 16.31, 80.44, "Guntur", "Tenali", "Mangalagiri", "Tadepalli"),
        P("Palnadu", 16.24, 80.05, "Palnadu", "Narasaraopet", "Chilakaluripeta", "Chilakaluripet", "Sattenapalli", "Macherla"),
        P("Bapatla", 15.90, 80.47, "Bapatla", "Chirala", "Repalle"),
        P("Prakasam", 15.50, 80.05, "Prakasam", "Ongole", "Markapur", "Kandukur"),
        P("Nellore", 14.44, 79.97, "Nellore", "Kavali", "Gudur", "Sullurpeta"),
        P("Tirupati", 13.63, 79.42, "Tirupati", "Srikalahasti", "Chandragiri"),
        P("Chittoor", 13.22, 79.10, "Chittoor", "Madanapalle", "Punganur"),
        P("Annamayya", 14.05, 78.75, "Annamayya", "Rayachoti", "Rajampet"),
        P("Kadapa", 14.47, 78.82, "Kadapa", "Cuddapah", "Proddatur", "Pulivendula"),
        P("Anantapur", 14.68, 77.60, "Anantapur", "Anantapuramu", "Hindupur", "Dharmavaram", "Tadipatri"),
        P("Sri Sathya Sai", 14.17, 77.81, "Puttaparthi", "Sri Sathya Sai", "Kadiri"),
        P("Kurnool", 15.83, 78.04, "Kurnool", "Adoni", "Yemmiganur"),
        P("Nandyal", 15.48, 78.48, "Nandyal", "Atmakur"),
        P("Hyderabad", 17.38, 78.48, "Hyderabad", "Secunderabad", "Hyd", "Kukatpally", "Miyapur", "Madhapur", "Gachibowli", "Hitech City", "Kondapur", "Uppal", "LB Nagar", "Dilsukhnagar"),
        P("Rangareddy", 17.25, 78.20, "Rangareddy", "Ranga Reddy", "Shamshabad", "Ibrahimpatnam"),
        P("Medchal-Malkajgiri", 17.63, 78.48, "Medchal", "Malkajgiri", "Kompally"),
        P("Sangareddy", 17.62, 78.08, "Sangareddy", "Patancheru", "Zaheerabad"),
        P("Warangal", 17.97, 79.60, "Warangal", "Hanamkonda", "Kazipet"),
        P("Karimnagar", 18.44, 79.13, "Karimnagar", "Jagtial", "Peddapalli"),
        P("Khammam", 17.25, 80.15, "Khammam", "Kothagudem", "Bhadrachalam"),
        P("Nalgonda", 17.05, 79.27, "Nalgonda", "Suryapet", "Miryalaguda"),
        P("Nizamabad", 18.67, 78.09, "Nizamabad", "Kamareddy"),
        P("Adilabad", 19.67, 78.53, "Adilabad", "Mancherial"),
        P("Mahbubnagar", 16.74, 77.99, "Mahbubnagar", "Mahabubnagar", "Gadwal"),
        P("Medak", 18.05, 78.26, "Medak", "Siddipet"),
        P("Bengaluru", 12.97, 77.59, "Bangalore", "Bengaluru", "Whitefield", "Electronic City"),
        P("Chennai", 13.08, 80.27, "Chennai", "Madras"),
        P("Pune", 18.52, 73.86, "Pune"),
        P("Mumbai", 19.08, 72.88, "Mumbai", "Bombay", "Navi Mumbai", "Thane"),
        P("Bhubaneswar", 20.30, 85.82, "Bhubaneswar"),
        P("Berhampur", 19.31, 84.79, "Berhampur", "Brahmapur", "Ganjam"),
        P("Delhi", 28.61, 77.21, "Delhi", "New Delhi", "Gurgaon", "Gurugram", "Noida"),
        P("Kolkata", 22.57, 88.36, "Kolkata", "Calcutta"),
    };

    private static Place P(string district, double lat, double lon, params string[] aliases) =>
        new(district, lat, lon, aliases.Append(district).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());

    /// <summary>Finds the most likely district named in an address, or null.</summary>
    public static string? FindDistrict(string? address)
    {
        return FindPlace(address)?.District;
    }

    private static Place? FindPlace(string? address)
    {
        if (Na.IsNa(address))
            return null;
        var text = address!;

        // "Anakapalli Dist." / "Bapatla -dist" is the strongest hint.
        foreach (Match m in Regex.Matches(text, @"(?<name>[A-Za-z][A-Za-z ]{2,25}?)\s*[-.,]?\s*(dist\b|district\b)", RegexOptions.IgnoreCase))
        {
            var name = m.Groups["name"].Value.Trim();
            // Try the last 1-2 words in front of "Dist".
            var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (var n = Math.Min(2, words.Length); n >= 1; n--)
            {
                var candidate = string.Join(" ", words.Skip(words.Length - n));
                var hit = Lookup(candidate);
                if (hit is not null)
                    return hit;
            }
        }

        // Otherwise the longest known place name that appears in the address.
        Place? best = null;
        var bestLen = 0;
        foreach (var place in Places)
        {
            foreach (var alias in place.Aliases)
            {
                if (alias.Length > bestLen && Regex.IsMatch(text, $@"\b{Regex.Escape(alias)}\b", RegexOptions.IgnoreCase))
                {
                    best = place;
                    bestLen = alias.Length;
                }
            }
        }
        return best;
    }

    private static Place? Lookup(string name)
    {
        var exact = Places.FirstOrDefault(p => p.Aliases.Any(a => a.Equals(name, StringComparison.OrdinalIgnoreCase)));
        if (exact is not null)
            return exact;

        // People misspell district names ("Visakhapatanm"); allow a small phonetic distance on longer names.
        var key = TextUtil.PhoneticKey(name);
        if (key.Length < 6)
            return null;
        var allowed = key.Length >= 9 ? 2 : 1;
        return Places
            .Select(p => (Place: p, Dist: p.Aliases.Min(a => TextUtil.Levenshtein(key, TextUtil.PhoneticKey(a)))))
            .Where(x => x.Dist <= allowed)
            .OrderBy(x => x.Dist)
            .Select(x => x.Place)
            .FirstOrDefault();
    }

    public static LocationInfo Resolve(string? address, LocationInfo bride, double maxKm)
    {
        var info = new LocationInfo { Text = Na.IsNa(address) ? Na.Value : address!.Trim() };
        var place = FindPlace(address);
        if (place is null)
            return info;

        info.District = place.District;
        var brideDistrict = Places.FirstOrDefault(p => p.District.Equals(bride.District, StringComparison.OrdinalIgnoreCase));
        if (brideDistrict is null)
            return info;

        info.DistanceKm = Math.Round(Haversine(brideDistrict.Lat, brideDistrict.Lon, place.Lat, place.Lon), 0);
        info.Priority = info.DistanceKm <= maxKm ? "Near" : "Far";
        return info;
    }

    public static LocationInfo ResolveBride(string? address)
    {
        var place = FindPlace(address);
        return new LocationInfo
        {
            Text = Na.IsNa(address) ? Na.Value : address!.Trim(),
            District = place?.District ?? Na.Value,
        };
    }

    private static double Haversine(double lat1, double lon1, double lat2, double lon2)
    {
        const double R = 6371.0;
        double ToRad(double d) => d * Math.PI / 180.0;
        var dLat = ToRad(lat2 - lat1);
        var dLon = ToRad(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRad(lat1)) * Math.Cos(ToRad(lat2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return R * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }
}
