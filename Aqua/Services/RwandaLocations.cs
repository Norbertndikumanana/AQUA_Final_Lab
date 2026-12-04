namespace Aqua.Services
{
    // Provinces and districts of Rwanda (for the cascading Location selects).
    // Sectors: suggestions for the Kigali districts; for other districts the sector is typed in.
    public static class RwandaLocations
    {
        public static readonly Dictionary<string, string[]> Districts = new()
        {
            ["Kigali City"] = new[] { "Gasabo", "Kicukiro", "Nyarugenge" },
            ["Northern Province"] = new[] { "Burera", "Gakenke", "Gicumbi", "Musanze", "Rulindo" },
            ["Southern Province"] = new[] { "Gisagara", "Huye", "Kamonyi", "Muhanga", "Nyamagabe", "Nyanza", "Nyaruguru", "Ruhango" },
            ["Eastern Province"] = new[] { "Bugesera", "Gatsibo", "Kayonza", "Kirehe", "Ngoma", "Nyagatare", "Rwamagana" },
            ["Western Province"] = new[] { "Karongi", "Ngororero", "Nyabihu", "Nyamasheke", "Rubavu", "Rusizi", "Rutsiro" }
        };

        public static readonly Dictionary<string, string[]> Sectors = new()
        {
            ["Gasabo"] = new[] { "Bumbogo", "Gatsata", "Gikomero", "Gisozi", "Jabana", "Jali", "Kacyiru", "Kimihurura", "Kimironko", "Kinyinya", "Ndera", "Nduba", "Remera", "Rusororo", "Rutunga" },
            ["Kicukiro"] = new[] { "Gahanga", "Gatenga", "Gikondo", "Kagarama", "Kanombe", "Kicukiro", "Kigarama", "Masaka", "Niboye", "Nyarugunga" },
            ["Nyarugenge"] = new[] { "Gitega", "Kanyinya", "Kigali", "Kimisagara", "Mageragere", "Muhima", "Nyakabanda", "Nyamirambo", "Nyarugenge", "Rwezamenyo" }
        };

        public static bool IsValid(string? province, string? district) =>
            province != null && district != null &&
            Districts.TryGetValue(province, out var list) && list.Contains(district);
    }
}
