using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

internal sealed class Bag
{
    public string Id;
    public double X, Y, Distance;
    public int Items;
    public long Value;
}

internal sealed class Snapshot
{
    public readonly List<Bag> Bags = new List<Bag>();
    public string Session = "", Map = "", Mode = "", Acknowledged = "";
    public bool Live, Protected;
    public double Walk = 1, Jump = 1, Health, MaxHealth, Xp = -1;
    public long Value, Cash = -1;
    public int Seconds, Players, Options, Rounds = -1, Level = -1;
    public string EconomyAck = "", EconomyResult = "";

    public bool PracticeReady { get { return Mode == "solo" || Mode == "private"; } }
    public bool EconomyReady { get { return (PracticeReady || Mode == "menu_private") && Cash >= 0; } }

    public static Snapshot Read(string path)
    {
        try
        {
            if (!File.Exists(path) || DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > TimeSpan.FromSeconds(4))
                return new Snapshot();
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream))
            {
                string header = reader.ReadLine();
                if (header == null) return new Snapshot();
                string[] fields = header.Split('\t');
                if (fields.Length != 20 || fields[0] != "HEIST5") return new Snapshot();
                var result = new Snapshot {
                    Session = fields[1], Map = fields[2], Mode = fields[3], Live = true,
                    Seconds = (int)Integer(fields[4]), Walk = Number(fields[5]), Jump = Number(fields[6]),
                    Protected = fields[7] == "1", Value = Integer(fields[8]), Acknowledged = fields[9],
                    Players = (int)Integer(fields[10]), Health = Number(fields[11]), MaxHealth = Number(fields[12]),
                    Options = (int)Integer(fields[13]), Cash = Integer(fields[14]), Rounds = (int)Integer(fields[15]),
                    Level = (int)Integer(fields[16]), Xp = Number(fields[17]), EconomyAck = fields[18], EconomyResult = fields[19]
                };
                string line;
                while (result.Bags.Count < 100 && (line = reader.ReadLine()) != null)
                {
                    fields = line.Split('\t');
                    if (fields.Length != 7 || fields[0] != "B") continue;
                    result.Bags.Add(new Bag {
                        Id = fields[1], X = Number(fields[2]), Y = Number(fields[3]), Distance = Number(fields[4]),
                        Items = (int)Integer(fields[5]), Value = Integer(fields[6])
                    });
                }
                result.Bags.Sort((a, b) => a.Distance.CompareTo(b.Distance));
                return result;
            }
        }
        catch (IOException) { return new Snapshot(); }
        catch (UnauthorizedAccessException) { return new Snapshot(); }
    }

    private static double Number(string value)
    {
        double n;
        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out n) &&
            !double.IsNaN(n) && !double.IsInfinity(n) ? n : 0;
    }

    private static long Integer(string value)
    {
        long n;
        return long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? n : 0;
    }

    public static Snapshot Demo()
    {
        var result = new Snapshot {
            Session = "preview", Map = "Jewellery Store", Live = true, Mode = "private", Players = 1,
            Value = 18400, Cash = 55331, Level = 7, Xp = 82.185, Options = 8, Seconds = 218, Walk = 1.5, Jump = 1, Health = 84, MaxHealth = 100
        };
        result.Bags.Add(new Bag { Id = "1", X = -5, Y = 8, Distance = 9.4, Items = 3, Value = 9200 });
        result.Bags.Add(new Bag { Id = "2", X = 13, Y = 16, Distance = 20.6, Items = 2, Value = 6400 });
        result.Bags.Add(new Bag { Id = "3", X = 24, Y = -10, Distance = 26, Items = 1, Value = 2800 });
        return result;
    }
}
