using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace PTS.Web.Services;

public record CadreFactory(int Id, string Name);

// One line (team) of the cadre database for one day.
public class CadreLine
{
    public int SectionId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int Sort { get; set; }
    public int Budget { get; set; }
    public int Allocated { get; set; }
    public int Absent { get; set; }
    public int HelperAllocated { get; set; }
    public int HelperAbsent { get; set; }
    public int Jumpers { get; set; }              // jumpers sent to this team that day
}

public class CadreSkill
{
    public string Category { get; set; } = string.Empty;
    public string Grade { get; set; } = string.Empty;
    public double Benchmark { get; set; }
    public int Count { get; set; }
}

public class CadreSnapshot
{
    public int FactoryId { get; set; }
    public string FactoryName { get; set; } = string.Empty;
    public DateTime DataDate { get; set; }
    public int PoolPresent { get; set; }          // jumper pool: allocated - absent
    public int PoolAssigned { get; set; }         // jumpers already sent to teams
    public List<CadreLine> Lines { get; set; } = new();
    public string SkillMonth { get; set; } = string.Empty;
    public List<CadreSkill> Skills { get; set; } = new();
}

// Reads the cadre database (daily budget / allocated / absent per team, jumpers, skill grades). Read-only: SELECT statements only.
public class CadreService
{
    private readonly string? _cs;

    public CadreService(IConfiguration config)
    {
        _cs = config.GetConnectionString("CadreConnection");
    }

    public bool Configured => !string.IsNullOrWhiteSpace(_cs);

    // The cadre database belongs to another system: PTS may only READ it. Every command goes through this check, so a statement
    // that is not a plain SELECT (insert, update, delete, drop, exec ...) is refused before it is ever sent to the server.
    private static readonly Regex Forbidden = new(@"(INSERT|UPDATE|DELETE|MERGE|DROP|ALTER|CREATE|TRUNCATE|EXEC|EXECUTE|GRANT|REVOKE|INTO)", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static SqlCommand ReadOnlyCommand(string sql, SqlConnection cn)
    {
        if (!sql.TrimStart().StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) || Forbidden.IsMatch(sql))
            throw new InvalidOperationException("The cadre database is read-only for PTS.");
        return new SqlCommand(sql, cn);
    }

    private const int SewingDepartment = 1;
    private static readonly string[] NotALine = { "JUMPER POOL", "PRE-ALLOCATION SECTION" };

    public async Task<List<CadreFactory>> GetFactoriesAsync()
    {
        var list = new List<CadreFactory>();
        if (!Configured) return list;
        await using var cn = new SqlConnection(_cs);
        await cn.OpenAsync();
        await using var cmd = ReadOnlyCommand("SELECT Id, Name FROM Factories ORDER BY SortOrder, Name", cn);
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(new CadreFactory(r.GetInt32(0), r.GetString(1)));
        return list;
    }

    // The lines of one factory for one day. If the day has no entries, the latest earlier day that has some is used.
    public async Task<CadreSnapshot?> GetAsync(int factoryId, DateTime date)
    {
        if (!Configured) return null;
        await using var cn = new SqlConnection(_cs);
        await cn.OpenAsync();

        string? factoryName;
        await using (var cmd = ReadOnlyCommand("SELECT Name FROM Factories WHERE Id=@f", cn))
        {
            cmd.Parameters.AddWithValue("@f", factoryId);
            factoryName = await cmd.ExecuteScalarAsync() as string;
        }
        if (factoryName is null) return null;

        DateTime? dataDate;
        await using (var cmd = ReadOnlyCommand("SELECT MAX(Date) FROM Entries WHERE FactoryId=@f AND Date<=@d", cn))
        {
            cmd.Parameters.AddWithValue("@f", factoryId);
            cmd.Parameters.AddWithValue("@d", date.Date.AddDays(1).AddTicks(-1));
            dataDate = await cmd.ExecuteScalarAsync() is DateTime dt ? dt : null;
        }
        var snap = new CadreSnapshot { FactoryId = factoryId, FactoryName = factoryName, DataDate = (dataDate ?? date).Date };
        if (dataDate is null) return snap;

        var sections = new Dictionary<int, (string Name, int Dept, int Sort)>();
        await using (var cmd = ReadOnlyCommand("SELECT Id, Name, DepartmentId, SortOrder FROM Sections", cn))
        await using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync()) sections[r.GetInt32(0)] = (r.GetString(1), r.GetInt32(2), r.GetInt32(3));

        var lines = new Dictionary<int, CadreLine>();
        CadreLine? Line(int sid)
        {
            if (!sections.TryGetValue(sid, out var s) || s.Dept != SewingDepartment || NotALine.Contains(s.Name, StringComparer.OrdinalIgnoreCase)) return null;
            if (!lines.TryGetValue(sid, out var l)) lines[sid] = l = new CadreLine { SectionId = sid, Name = s.Name, Sort = s.Sort };
            return l;
        }

        await using (var cmd = ReadOnlyCommand("SELECT SectionId, SUM(Budget), SUM(Allocated), SUM(Absent) FROM Entries WHERE FactoryId=@f AND Date=@d GROUP BY SectionId", cn))
        {
            cmd.Parameters.AddWithValue("@f", factoryId); cmd.Parameters.AddWithValue("@d", snap.DataDate);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var sid = r.GetInt32(0);
                var alloc = r.IsDBNull(2) ? 0 : r.GetInt32(2); var abs = r.IsDBNull(3) ? 0 : r.GetInt32(3);
                if (sections.TryGetValue(sid, out var s) && s.Name.Equals("JUMPER POOL", StringComparison.OrdinalIgnoreCase)) { snap.PoolPresent += Math.Max(0, alloc - abs); continue; }
                var l = Line(sid); if (l is null) continue;
                l.Budget = r.IsDBNull(1) ? 0 : r.GetInt32(1); l.Allocated = alloc; l.Absent = abs;
            }
        }
        await using (var cmd = ReadOnlyCommand("SELECT SectionId, SUM(Allocated), SUM(Absent) FROM HelperEntries WHERE FactoryId=@f AND Date=@d GROUP BY SectionId", cn))
        {
            cmd.Parameters.AddWithValue("@f", factoryId); cmd.Parameters.AddWithValue("@d", snap.DataDate);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var l = Line(r.GetInt32(0)); if (l is null) continue;
                l.HelperAllocated = r.IsDBNull(1) ? 0 : r.GetInt32(1); l.HelperAbsent = r.IsDBNull(2) ? 0 : r.GetInt32(2);
            }
        }
        await using (var cmd = ReadOnlyCommand("SELECT SectionId, SUM([Count]) FROM JumperAllocations WHERE FactoryId=@f AND Date=@d GROUP BY SectionId", cn))
        {
            cmd.Parameters.AddWithValue("@f", factoryId); cmd.Parameters.AddWithValue("@d", snap.DataDate);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var n = r.IsDBNull(1) ? 0 : r.GetInt32(1);
                snap.PoolAssigned += n;
                var l = Line(r.GetInt32(0)); if (l is not null) l.Jumpers += n;
            }
        }
        snap.Lines = lines.Values.OrderBy(l => l.Sort).ThenBy(l => l.Name).ToList();

        // skill grades: the latest month on or before the day
        var ym = snap.DataDate.Year * 100 + snap.DataDate.Month;
        await using (var cmd = ReadOnlyCommand(@"
            SELECT g.Category, g.Name, g.Benchmark, ISNULL(x.Cnt, 0), x.Ym
            FROM SkillGrade g
            LEFT JOIN (
                SELECT GradeId, [Count] AS Cnt, (Year*100+Month) AS Ym,
                       ROW_NUMBER() OVER (PARTITION BY GradeId ORDER BY Date DESC, Id DESC) AS rn
                FROM SkillCount
                WHERE FactoryId=@f AND (Year*100+Month) = (SELECT MAX(Year*100+Month) FROM SkillCount WHERE FactoryId=@f AND (Year*100+Month) <= @ym)
            ) x ON x.GradeId = g.Id AND x.rn = 1
            WHERE g.IsActive = 1 ORDER BY g.SortOrder", cn))
        {
            cmd.Parameters.AddWithValue("@f", factoryId); cmd.Parameters.AddWithValue("@ym", ym);
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                snap.Skills.Add(new CadreSkill { Category = r.GetString(0), Grade = r.GetString(1), Benchmark = r.IsDBNull(2) ? 0 : r.GetDouble(2), Count = r.GetInt32(3) });
                if (!r.IsDBNull(4) && snap.SkillMonth == "") { var y = r.GetInt32(4); snap.SkillMonth = new DateTime(y / 100, y % 100, 1).ToString("MMMM yyyy"); }
            }
        }
        return snap;
    }
}
