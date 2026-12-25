using System.Text;
using System.Text.Json;
using ProfileMatcher.Core.Configuration;
using ProfileMatcher.Core.Models;

namespace ProfileMatcher.Core.Storage;

/// <summary>
/// followup.json: one common file for all follow-ups. Each entry links to the groom profile json by id and path;
/// the path is updated when the profile moves to another folder.
/// </summary>
public sealed class FollowUpStore
{
    private readonly string _file;
    private readonly object _gate = new();

    public FollowUpStore(string file) => _file = file;

    public List<FollowUp> LoadAll()
    {
        lock (_gate)
            return Read();
    }

    public FollowUp Add(GroomProfile profile, string profileJsonPath, DateTime date, string note)
    {
        lock (_gate)
        {
            var all = Read();
            var f = new FollowUp
            {
                ProfileId = profile.ProfileId,
                ProfileName = profile.FullName,
                ProfileJsonPath = profileJsonPath,
                Date = date.Date,
                Note = note.Trim(),
            };
            all.Add(f);
            Write(all);
            return f;
        }
    }

    public void SetDone(Guid id, bool done) => Update(id, f => f.Done = done);

    public void Remove(Guid id)
    {
        lock (_gate)
        {
            var all = Read();
            all.RemoveAll(f => f.Id == id);
            Write(all);
        }
    }

    public void UpdateProfilePath(Guid profileId, string newJsonPath)
    {
        lock (_gate)
        {
            var all = Read();
            var changed = false;
            foreach (var f in all.Where(f => f.ProfileId == profileId))
            {
                f.ProfileJsonPath = newJsonPath;
                changed = true;
            }
            if (changed)
                Write(all);
        }
    }

    public List<FollowUp> Due(DateTime today) =>
        LoadAll().Where(f => !f.Done && f.Date.Date <= today.Date).OrderBy(f => f.Date).ToList();

    private void Update(Guid id, Action<FollowUp> change)
    {
        lock (_gate)
        {
            var all = Read();
            var f = all.FirstOrDefault(x => x.Id == id);
            if (f is null)
                return;
            change(f);
            Write(all);
        }
    }

    private List<FollowUp> Read()
    {
        if (!File.Exists(_file))
            return new List<FollowUp>();
        var json = File.ReadAllText(_file, Encoding.UTF8);
        if (string.IsNullOrWhiteSpace(json))
            return new List<FollowUp>();
        return JsonSerializer.Deserialize<List<FollowUp>>(json, AppSettings.JsonOptions) ?? new List<FollowUp>();
    }

    private void Write(List<FollowUp> all)
    {
        var dir = Path.GetDirectoryName(_file);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        // Write to a temp file first so a crash cannot leave a half-written followup.json.
        var tmp = _file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(all, AppSettings.JsonOptions), new UTF8Encoding(false));
        File.Move(tmp, _file, overwrite: true);
    }
}
