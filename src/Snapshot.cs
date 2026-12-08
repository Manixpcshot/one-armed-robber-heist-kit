using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

internal sealed class Bag
{
    public string Id;
    public double X,Y,Distance;
    public int Items;
    public long Value;
}

internal sealed class Snapshot
{
    public readonly List<Bag> Bags=new List<Bag>();
    public string Session="",Map="";
    public bool Live,Solo,Protected;
    public double Walk=1,Jump=1;
    public long Value;
    public int Seconds;

    public static Snapshot Read(string path)
    {
        try
        {
            if(!File.Exists(path)||DateTime.UtcNow-File.GetLastWriteTimeUtc(path)>TimeSpan.FromSeconds(4)) return new Snapshot();
            using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var reader=new StreamReader(stream))
            {
                string first=reader.ReadLine();
                if(first==null) return new Snapshot();
                string[] fields=first.Split('\t');
                if(fields.Length!=9||fields[0]!="HEIST1") return new Snapshot();
                var result=new Snapshot {
                    Session=fields[1], Map=fields[2], Solo=fields[3]=="1", Live=true, Seconds=(int)Integer(fields[4]),
                    Walk=Number(fields[5]), Jump=Number(fields[6]), Protected=fields[7]=="1", Value=Integer(fields[8])
                };
                string line;
                while(result.Bags.Count<100&&(line=reader.ReadLine())!=null)
                {
                    fields=line.Split('\t');
                    if(fields.Length!=7||fields[0]!="B") continue;
                    result.Bags.Add(new Bag { Id=fields[1], X=Number(fields[2]),Y=Number(fields[3]),
                        Distance=Number(fields[4]),Items=(int)Integer(fields[5]),Value=Integer(fields[6]) });
                }
                result.Bags.Sort((a,b)=>a.Distance.CompareTo(b.Distance));
                return result;
            }
        }
        catch(IOException) { return new Snapshot(); }
        catch(UnauthorizedAccessException) { return new Snapshot(); }
    }

    private static double Number(string value)
    {
        double n;
        return double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out n)&&!double.IsNaN(n)&&!double.IsInfinity(n)?n:0;
    }
    private static long Integer(string value)
    {
        long n;
        return long.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out n)?n:0;
    }

    public static Snapshot Demo()
    {
        var result=new Snapshot { Session="preview",Map="Small Bank · Demo",Live=true,Solo=true,Value=18400,Seconds=218 };
        result.Bags.Add(new Bag { Id="1",X=-5,Y=8,Distance=9.4,Items=3,Value=9200 });
        result.Bags.Add(new Bag { Id="2",X=13,Y=16,Distance=20.6,Items=2,Value=6400 });
        result.Bags.Add(new Bag { Id="3",X=24,Y=-10,Distance=26,Items=1,Value=2800 });
        return result;
    }
}
