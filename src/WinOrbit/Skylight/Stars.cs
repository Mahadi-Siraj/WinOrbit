namespace WinOrbit.Skylight;

/// <summary>A star you can see from a town. <paramref name="Warm"/>: -1 blue, 0 white, 1 orange.</summary>
internal sealed record Star(string Name, double Ra, double Dec, double Mag, double Warm)
{
    internal Aim At { get; } = Aim.Star(Ra * 15, Dec);
}

/// <summary>
/// The bright stars where they really are (right ascension in hours, declination in degrees, for the year 2000) and the
/// figures people see in them. The faint ones between them are strewn, thicker along the Milky Way.
/// </summary>
internal static class Stars
{
    internal static readonly Star[] Bright =
    [
        new("Sirius", 6.7525, -16.716, -1.46, -0.4), new("Canopus", 6.3992, -52.696, -0.74, 0), new("Rigil Kentaurus", 14.66, -60.834, -0.27, 0.3), new("Arcturus", 14.261, 19.182, -0.05, 0.8),
        new("Vega", 18.6156, 38.784, 0.03, -0.4), new("Capella", 5.2782, 45.998, 0.08, 0.35), new("Rigel", 5.2423, -8.202, 0.13, -0.7), new("Procyon", 7.655, 5.225, 0.34, 0.1),
        new("Achernar", 1.6286, -57.237, 0.46, -0.8), new("Betelgeuse", 5.9195, 7.407, 0.5, 1), new("Hadar", 14.0637, -60.373, 0.61, -0.9), new("Altair", 19.8464, 8.868, 0.76, -0.1),
        new("Acrux", 12.4433, -63.099, 0.76, -0.9), new("Aldebaran", 4.5987, 16.509, 0.86, 0.95), new("Antares", 16.4901, -26.432, 0.96, 1), new("Spica", 13.4199, -11.161, 0.97, -0.9),
        new("Pollux", 7.7553, 28.026, 1.14, 0.6), new("Fomalhaut", 22.9608, -29.622, 1.16, -0.2), new("Deneb", 20.6905, 45.28, 1.25, -0.3), new("Mimosa", 12.7953, -59.689, 1.25, -0.9),
        new("Regulus", 10.1395, 11.967, 1.39, -0.6), new("Adhara", 6.9771, -28.972, 1.5, -0.9), new("Castor", 7.5767, 31.888, 1.58, -0.3), new("Gacrux", 12.5194, -57.113, 1.63, 1),
        new("Shaula", 17.5601, -37.104, 1.62, -0.9), new("Bellatrix", 5.4189, 6.35, 1.64, -0.9), new("Elnath", 5.4382, 28.608, 1.65, -0.6), new("Miaplacidus", 9.22, -69.717, 1.69, -0.2),
        new("Alnilam", 5.6036, -1.202, 1.69, -0.8), new("Alnitak", 5.6793, -1.943, 1.77, -0.8), new("Mintaka", 5.5334, -0.299, 2.23, -0.8), new("Saiph", 5.7959, -9.67, 2.09, -0.8),
        new("Meissa", 5.5856, 9.934, 3.39, -0.8), new("Hatysa", 5.5906, -5.91, 2.75, -0.8), new("Alnair", 22.1372, -46.961, 1.74, -0.6), new("Alioth", 12.9005, 55.96, 1.77, -0.3),
        new("Dubhe", 11.0621, 61.751, 1.79, 0.7), new("Merak", 11.0307, 56.382, 2.37, -0.3), new("Phecda", 11.8972, 53.695, 2.44, -0.3), new("Megrez", 12.2571, 57.033, 3.31, -0.2),
        new("Mizar", 13.3987, 54.925, 2.27, -0.3), new("Alkaid", 13.7923, 49.313, 1.86, -0.7), new("Mirfak", 3.4054, 49.861, 1.79, 0.2), new("Algol", 3.1361, 40.956, 2.12, -0.4),
        new("Wezen", 7.1399, -26.393, 1.84, 0.3), new("Aludra", 7.4016, -29.303, 2.45, -0.6), new("Mirzam", 6.3783, -17.956, 1.98, -0.9), new("Kaus Australis", 18.4029, -34.385, 1.85, -0.3),
        new("Kaus Media", 18.3499, -29.828, 2.7, 0.8), new("Kaus Borealis", 18.4662, -25.422, 2.81, 0.7), new("Nunki", 18.9211, -26.297, 2.05, -0.8), new("Ascella", 19.0435, -29.88, 2.59, -0.2),
        new("Phi Sagittarii", 18.7609, -26.991, 3.17, -0.6), new("Tau Sagittarii", 19.1157, -27.67, 3.32, 0.8), new("Alnasl", 18.0968, -30.424, 2.98, 0.7), new("Avior", 8.3752, -59.51, 1.86, 0.8),
        new("Sargas", 17.622, -42.998, 1.87, 0.1), new("Menkalinan", 5.9921, 44.947, 1.9, -0.2), new("Mahasim", 5.9954, 37.213, 2.62, -0.4), new("Hassaleh", 4.9499, 33.166, 2.69, 0.9),
        new("Atria", 16.8111, -69.028, 1.92, 0.9), new("Alhena", 6.6285, 16.399, 1.92, -0.3), new("Peacock", 20.4275, -56.735, 1.94, -0.8), new("Polaris", 2.5303, 89.264, 1.98, 0.3),
        new("Alphard", 9.4598, -8.659, 1.98, 0.9), new("Hamal", 2.1196, 23.463, 2, 0.8), new("Sheratan", 1.9107, 20.808, 2.64, -0.1), new("Algieba", 10.3329, 19.842, 2.08, 0.7),
        new("Denebola", 11.8177, 14.572, 2.11, -0.2), new("Zosma", 11.2351, 20.524, 2.56, -0.1), new("Chertan", 11.2373, 15.43, 3.33, -0.3), new("Eta Leonis", 10.1222, 16.763, 3.48, -0.3),
        new("Adhafera", 10.2782, 23.417, 3.43, 0.1), new("Rasalas", 9.8794, 26.007, 3.88, 0.8), new("Epsilon Leonis", 9.7642, 23.774, 2.97, 0.4), new("Diphda", 0.7265, -17.987, 2.02, 0.7),
        new("Mirach", 1.1622, 35.621, 2.05, 1), new("Alpheratz", 0.1398, 29.09, 2.06, -0.6), new("Almach", 2.065, 42.33, 2.1, 0.8), new("Kochab", 14.8451, 74.156, 2.08, 0.9),
        new("Pherkad", 15.3455, 71.834, 3, -0.1), new("Rasalhague", 17.5822, 12.56, 2.07, -0.1), new("Alphecca", 15.5781, 26.715, 2.23, -0.3), new("Sadr", 20.3705, 40.257, 2.23, 0.3),
        new("Aljanah", 20.7702, 33.97, 2.48, 0.7), new("Fawaris", 19.7496, 45.131, 2.87, -0.4), new("Albireo", 19.512, 27.96, 3.05, 0.7), new("Schedar", 0.6751, 56.537, 2.24, 0.8),
        new("Caph", 0.153, 59.15, 2.28, 0), new("Gamma Cassiopeiae", 0.9451, 60.717, 2.47, -0.8), new("Ruchbah", 1.4303, 60.235, 2.68, -0.2), new("Segin", 1.9066, 63.67, 3.35, -0.7),
        new("Eltanin", 17.9434, 51.489, 2.24, 0.95), new("Rastaban", 17.5072, 52.301, 2.79, 0.6), new("Dschubba", 16.0056, -22.622, 2.29, -0.7), new("Larawag", 16.8361, -34.293, 2.29, 0.8),
        new("Acrab", 16.0906, -19.805, 2.56, -0.6), new("Fang", 15.9809, -26.114, 2.89, -0.8), new("Alniyat", 16.3531, -25.593, 2.9, -0.5), new("Paikauhale", 16.598, -28.216, 2.82, -0.9),
        new("Xamidimura", 16.8645, -38.047, 3, -0.8), new("Zeta Scorpii", 16.9097, -42.361, 3.62, 0.9), new("Eta Scorpii", 17.2026, -43.239, 3.32, 0.1), new("Lesath", 17.5127, -37.296, 2.7, -0.9),
        new("Girtab", 17.7081, -39.03, 2.39, -0.9), new("Enif", 21.7364, 9.875, 2.38, 0.95), new("Scheat", 23.0629, 28.083, 2.44, 1), new("Markab", 23.0794, 15.205, 2.49, -0.3),
        new("Algenib", 0.2206, 15.184, 2.83, -0.9), new("Izar", 14.7498, 27.074, 2.37, 0.7), new("Muphrid", 13.9114, 18.398, 2.68, 0.3), new("Alderamin", 21.3097, 62.586, 2.45, -0.1),
        new("Sabik", 17.173, -15.725, 2.43, -0.2), new("Aspidiske", 9.2848, -59.275, 2.21, 0.1), new("Alsephina", 8.7451, -54.709, 1.93, -0.2), new("Suhail", 9.1333, -43.433, 2.21, 1),
        new("Naos", 8.0597, -40.003, 2.21, -0.9), new("Gamma Velorum", 8.1589, -47.337, 1.75, -0.9), new("Menkent", 14.1114, -36.37, 2.06, 0.7), new("Unukalhai", 15.7378, 6.426, 2.63, 0.8),
        new("Zubeneschamali", 15.2834, -9.383, 2.61, -0.5), new("Zubenelgenubi", 14.848, -16.042, 2.75, -0.1), new("Gienah", 12.2634, -17.542, 2.58, -0.6), new("Kraz", 12.5731, -23.397, 2.65, 0.6),
        new("Algorab", 12.4977, -16.515, 2.94, -0.3), new("Minkar", 12.1687, -22.62, 3.02, 0.9), new("Porrima", 12.6943, -1.449, 2.74, 0.1), new("Vindemiatrix", 13.0363, 10.959, 2.85, 0.6),
        new("Cor Caroli", 12.9338, 38.318, 2.89, -0.6), new("Arneb", 5.5455, -17.822, 2.58, 0), new("Nihal", 5.4707, -20.759, 2.81, 0.5), new("Phact", 5.6608, -34.074, 2.65, -0.6),
        new("Ankaa", 0.4381, -42.306, 2.4, 0.8), new("Imai", 12.2524, -58.749, 2.79, -0.8), new("Alcyone", 3.7914, 24.105, 2.87, -0.6), new("Atlas", 3.8194, 24.053, 3.62, -0.6),
        new("Electra", 3.7479, 24.113, 3.7, -0.6), new("Maia", 3.7638, 24.368, 3.87, -0.6), new("Merope", 3.7721, 23.948, 4.14, -0.6), new("Taygeta", 3.7535, 24.467, 4.29, -0.6),
        new("Ain", 4.4769, 19.18, 3.53, 0.7), new("Gamma Tauri", 4.3299, 15.628, 3.65, 0.7), new("Theta Tauri", 4.4777, 15.871, 3.4, 0), new("Delta Tauri", 4.3822, 17.543, 3.77, 0.7),
        new("Tianguan", 5.6274, 21.143, 2.97, -0.7), new("Tejat", 6.3826, 22.514, 2.87, 1), new("Mebsuta", 6.7322, 25.131, 3.06, 0.9), new("Wasat", 7.3354, 21.982, 3.5, 0),
        new("Alzirr", 6.7548, 12.896, 3.35, 0.1), new("Propus", 6.248, 22.507, 3.3, 1), new("Sheliak", 18.8347, 33.363, 3.5, -0.2), new("Sulafat", 18.9824, 32.69, 3.25, -0.4),
        new("Tarazed", 19.771, 10.613, 2.72, 0.95), new("Alshain", 19.9219, 6.407, 3.71, 0.5), new("Beta Trianguli", 2.1591, 34.987, 3, -0.1), new("Kornephoros", 16.5037, 21.49, 2.77, 0.6),
        new("Zeta Herculis", 16.6881, 31.603, 2.81, 0.3), new("Pi Herculis", 17.2508, 36.809, 3.16, 0.9), new("Eta Herculis", 16.7149, 38.922, 3.5, 0.6), new("Epsilon Herculis", 17.0048, 30.926, 3.92, -0.2),
    ];

    /// <summary>The figures: a name, and the stars its lines join. "|" lifts the pen.</summary>
    internal static readonly (string Name, string[] Lines)[] Figures =
    [
        (Lang.Key("Orion"), ["Meissa", "Betelgeuse", "Alnitak", "Saiph", "Rigel", "Mintaka", "Bellatrix", "Meissa", "|", "Betelgeuse", "Bellatrix", "|", "Alnitak", "Alnilam", "Mintaka"]),
        (Lang.Key("The Big Dipper"), ["Alkaid", "Mizar", "Alioth", "Megrez", "Phecda", "Merak", "Dubhe", "Megrez"]),
        (Lang.Key("Cassiopeia"), ["Caph", "Schedar", "Gamma Cassiopeiae", "Ruchbah", "Segin"]),
        (Lang.Key("Cygnus, the swan"), ["Deneb", "Sadr", "Albireo", "|", "Fawaris", "Sadr", "Aljanah"]),
        (Lang.Key("Lyra, the lyre"), ["Vega", "Sheliak", "Sulafat", "Vega"]),
        (Lang.Key("Aquila, the eagle"), ["Tarazed", "Altair", "Alshain"]),
        (Lang.Key("Leo, the lion"), ["Epsilon Leonis", "Rasalas", "Adhafera", "Algieba", "Eta Leonis", "Regulus", "Chertan", "Denebola", "Zosma", "Algieba", "|", "Zosma", "Chertan"]),
        (Lang.Key("Gemini, the twins"), ["Castor", "Mebsuta", "Tejat", "Propus", "|", "Pollux", "Wasat", "Alhena", "|", "Castor", "Pollux"]),
        (Lang.Key("Taurus, the bull"), ["Elnath", "Ain", "Delta Tauri", "Gamma Tauri", "Theta Tauri", "Aldebaran", "Tianguan"]),
        (Lang.Key("The Pleiades"), ["Atlas", "Alcyone", "Merope", "Electra", "Taygeta", "Maia", "Alcyone"]),
        (Lang.Key("Auriga, the charioteer"), ["Capella", "Menkalinan", "Mahasim", "Elnath", "Hassaleh", "Capella"]),
        (Lang.Key("Canis Major, the great dog"), ["Mirzam", "Sirius", "Wezen", "Aludra", "|", "Wezen", "Adhara"]),
        (Lang.Key("Scorpius, the scorpion"), ["Acrab", "Dschubba", "Fang", "|", "Dschubba", "Alniyat", "Antares", "Paikauhale", "Larawag", "Xamidimura", "Zeta Scorpii", "Eta Scorpii", "Sargas", "Girtab", "Shaula", "Lesath"]),
        (Lang.Key("Sagittarius, the teapot"), ["Alnasl", "Kaus Media", "Kaus Borealis", "Phi Sagittarii", "Nunki", "Tau Sagittarii", "Ascella", "Kaus Australis", "Alnasl", "|", "Kaus Media", "Kaus Australis", "|", "Kaus Media", "Phi Sagittarii", "Ascella"]),
        (Lang.Key("The Southern Cross"), ["Gacrux", "Acrux", "|", "Mimosa", "Imai"]),
        (Lang.Key("Pegasus, the winged horse"), ["Alpheratz", "Scheat", "Markab", "Algenib", "Alpheratz", "|", "Markab", "Enif"]),
        (Lang.Key("Andromeda"), ["Alpheratz", "Mirach", "Almach"]),
        (Lang.Key("Hercules"), ["Pi Herculis", "Eta Herculis", "Zeta Herculis", "Epsilon Herculis", "Pi Herculis", "|", "Zeta Herculis", "Kornephoros"]),
        (Lang.Key("Corvus, the crow"), ["Gienah", "Algorab", "Kraz", "Minkar", "Gienah"]),
    ];

    internal static readonly Dictionary<string, Star> ByName = Bright.ToDictionary(s => s.Name);

    /// <summary>The middle of the Milky Way's band is a right angle away from here.</summary>
    internal static readonly Aim GalaxyPole = Aim.Star(192.859, 27.128), GalaxyHeart = Aim.Star(266.405, -28.936);

    /// <summary>The faint ones: the same every night.</summary>
    internal static readonly (Aim At, double Mag, double Warm)[] Faint = Strew();

    private static (Aim, double, double)[] Strew()
    {
        var dice = new Random(1610);        // the year Galileo saw that the Milky Way is stars
        var all = new List<(Aim, double, double)>();
        while (all.Count < 3600)
        {
            double z = dice.NextDouble() * 2 - 1, turn = dice.NextDouble() * Math.Tau, r = Math.Sqrt(1 - z * z);
            var at = new Aim(r * Math.Cos(turn), r * Math.Sin(turn), z);
            var off = at.Dot(GalaxyPole);
            if (dice.NextDouble() > 0.3 + 0.7 * Math.Exp(-off * off * 14)) continue;
            all.Add((at, 6.4 - 2.6 * Math.Pow(dice.NextDouble(), 2.2), dice.NextDouble() * 1.6 - 0.8));
        }
        return [.. all];
    }
}
