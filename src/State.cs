global using System;
global using System.Collections.Generic;
global using System.Diagnostics;
global using System.Globalization;
global using System.IO;
global using System.Linq;
global using System.Text;
global using System.Text.Json;
global using System.Text.RegularExpressions;
global using System.Threading;
global using System.Threading.Tasks;
using System.Security.Cryptography;

namespace Orbita;

internal enum Mode { Agent, Dictate, Look, Guide }
internal enum Phase { Idle, Listening, Transcribing, Thinking, Reviewing, Acting, Paused }

internal sealed class Preferences
{
    public int OnboardingVersion {get;set;}
    public FirstRunStatus OnboardingStatus {get;set;}
    public TutorialState TutorialStatus {get;set;}
    public Personalization Personal {get;set;}=new();
    public FirstRunDraft? OnboardingDraft {get;set;}
    public List<ModelSlot> Models {get;set;}=[new()];
    public List<string> FavoriteModels {get;set;}=[];
    public List<string> RecentModels {get;set;}=[];
    public bool ChainModels {get;set;}
    public int TeamMode {get;set;}
    public Dictionary<string,string> Routes {get;set;}=new();
    public string Language { get; set; } = "es";
    public string Microphone { get; set; } = "";
    public int Finish { get; set; } = 1;
    public string[] Tones { get; set; } = ["Natural", "Profesional", "Formal", "Natural"];
    public string Rules { get; set; } = "";
    public bool Speak { get; set; }
    public bool LivePreview { get; set; } = true;
    public bool Precise { get; set; }
    public bool SaveHistory { get; set; } = true;
    public bool Remember { get; set; }
    public bool Vision { get; set; } = true;
    public bool Control { get; set; } = true;
    public bool AudioControl { get; set; } = true;
    public bool Scheduling { get; set; } = true;
    public bool Edit { get; set; } = true;
    public bool Draft { get; set; } = true;
    public bool Launch { get; set; } = true;
    public bool Prompts { get; set; } = true;
    public bool AlwaysPill { get; set; } = true;
    public bool TopPill { get; set; }
    public bool Light { get; set; }
    public bool ReducedMotion { get; set; }
    public int Pace { get; set; } = 90;
    public int Threads { get; set; } = 4;
    public string Voice { get; set; } = "";
    public string Excluded { get; set; } = "";
    public Dictionary<string, string> Keys { get; set; } = new()
    {
        ["Voz"] = "Ctrl+Alt+Space", ["Dictado"] = "Ctrl+Alt+D",
        ["Panel"] = "Ctrl+Alt+O", ["Detener"] = "Ctrl+Alt+X",
        ["Último texto"] = "Ctrl+Alt+V", ["Recorte"] = "Ctrl+Alt+R"
    };
}

internal record Turn(DateTime When, string Kind, string Request, string Result,
    string Destination = "", double Seconds = 0, bool Failed = false);
internal record Phrase(string Heard, string Replacement, bool Snippet);
internal record MemoryItem(string Text);
internal record Alarm(Guid Id, string Text, DateTime Due, int Minutes = 0, bool Paused = false, bool Fired = false, bool IsAction=false);
internal record Routine(string Name, string Instructions);
internal record Metric(DateTime Day, int Words, double Seconds, int Turns);
internal record AppLink(string Name, string Location);

internal sealed class Profile
{
    public Preferences Options { get; set; } = new();
    public List<Turn> History { get; set; } = [];
    public List<Phrase> Words { get; set; } = [];
    public List<MemoryItem> Memories { get; set; } = [];
    public List<Alarm> Alarms { get; set; } = [];
    public List<Routine> Routines { get; set; } = [];
    public List<Metric> Stats { get; set; } = [];
    public List<AppLink> Apps { get; set; } = [];
    public List<string> Folders { get; set; } = [];
    public string Notebook { get; set; } = "";
    public List<ToolServer> Servers { get; set; } = [];
    public Dictionary<string,ActionBinding> Bindings {get;set;}=new();
    public HashSet<string> ManagedTools {get;set;}=[];
    public LocalDesk Desk {get;set;}=new();
    public GoogleAccess? Google {get;set;}

    // Freeze the mutable containers on the dispatcher. Serialization, DPAPI and disk I/O run off it.
    internal Profile Snapshot()
    {
        var frozen=(Profile)MemberwiseClone();
        frozen.Options=JsonSerializer.Deserialize<Preferences>(JsonSerializer.SerializeToUtf8Bytes(Options))!;
        frozen.History=[..History];frozen.Words=[..Words];frozen.Memories=[..Memories];frozen.Alarms=[..Alarms];
        frozen.Routines=[..Routines];frozen.Stats=[..Stats];frozen.Apps=[..Apps];frozen.Folders=[..Folders];
        frozen.Servers=[..Servers];frozen.Bindings=new(Bindings);frozen.ManagedTools=new(ManagedTools);
        frozen.Desk=Desk.Snapshot();
        frozen.Google=Google==null?null:new(){Client=Google.Client,Secret=Google.Secret,Refresh=Google.Refresh};
        return frozen;
    }

    public void Record(Turn item)
    {
        if (Options.SaveHistory)
        {
            History.Insert(0, item with {Request=item.Request.Limit(3000),Result=item.Result.Limit(16000)});
            if (History.Count > 500) History.RemoveRange(500, History.Count - 500);
        }
        if (item.Failed) return;
        bool dictation = item.Kind == "Dictado";
        var date = item.When.Date;
        int i = Stats.FindIndex(x => x.Day == date);
        var previous = i < 0 ? new Metric(date, 0, 0, 0) : Stats[i];
        var metric = previous with {
            Words = previous.Words + (dictation ? Regex.Count(item.Result, @"\S+") : 0),
            Seconds = previous.Seconds + (dictation ? item.Seconds : 0),
            Turns = previous.Turns + 1
        };
        if (i < 0) Stats.Add(metric);
        else Stats[i] = metric;
    }

    public string ReplaceWords(string value)
    {
        if (Words.Count == 0) return value;
        var map = Words.Where(p => !string.IsNullOrWhiteSpace(p.Heard))
            .DistinctBy(p => p.Heard, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(p => p.Heard, StringComparer.OrdinalIgnoreCase);
        if (map.Count == 0) return value;
        string pattern = @"(?<![\p{L}\p{N}_])(?:" +
            string.Join("|", map.Keys.OrderByDescending(x => x.Length).Select(Regex.Escape)) +
            @")(?![\p{L}\p{N}_])";
        return Regex.Replace(value, pattern, m => map.TryGetValue(m.Value, out var p) ? p.Replacement : m.Value,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));
    }

    public IEnumerable<Alarm> Tick(DateTime now)
    {
        for (int i = 0; i < Alarms.Count; i++)
        {
            var item = Alarms[i];
            if (item.Paused || item.Fired || item.Due > now) continue;
            Alarms[i] = item.Minutes <= 0 ? item with { Fired = true } :
                item with { Due = item.Due.AddMinutes(item.Minutes *
                    (1 + Math.Floor((now - item.Due).TotalMinutes / item.Minutes))) };
            yield return item;
        }
    }
}

internal sealed class Vault
{
    public string Folder { get; }
    public Profile Data { get; private set; }
    public string? Notice { get; private set; }
    private readonly string path;

    public Vault(string? testFolder = null)
    {
        var root=testFolder??OrbitaStorage.Data;
        Folder=Path.Combine(root,"1.3");
        Directory.CreateDirectory(Folder);
        path = Path.Combine(Folder, "perfil.dat");
        if(!File.Exists(path)&&!File.Exists(path+".respaldo")&&!File.Exists(path+".migrado"))
        {
            var previous=Path.Combine(root,"perfil.dat");
            if(File.Exists(previous)||File.Exists(previous+".respaldo"))
            {
                if(File.Exists(previous))File.Copy(previous,path,false);
                if(File.Exists(previous+".respaldo"))File.Copy(previous+".respaldo",path+".respaldo",false);
                Notice="Se copió tu perfil de la versión anterior. Los cambios de esta versión se guardan por separado.";
            }
            File.WriteAllText(path+".migrado","1.3");
        }
        Data = Load();
    }
    private Profile Load()
    {
        foreach (var file in new[] {path, path + ".respaldo"})
        {
            if (!File.Exists(file)) continue;
            try
            {
                var bytes = ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser);
                Profile data;
                try{data=JsonSerializer.Deserialize<Profile>(bytes)??throw new JsonException();}
                finally{CryptographicOperations.ZeroMemory(bytes);}
                if (file != path) Notice = "Se recuperó la copia anterior del perfil.";
                return data;
            }
            catch (Exception ex) when (ex is JsonException or CryptographicException)
            {
                File.Move(file, file + "." + Guid.NewGuid().ToString("N") + ".ilegible");
                Notice = "El perfil no se pudo leer. Se conservó una copia para recuperarlo.";
            }
        }
        // Only the absence of a profile is a fresh install. Never run setup over recovery data.
        var profile=new Profile();
        string root=Path.GetDirectoryName(Folder)!;
        if(Notice==null&&!File.Exists(Path.Combine(Folder,"voz-live.dat"))&&
            !File.Exists(Path.Combine(Folder,"activar-por-nombre"))&&
            !Directory.EnumerateFiles(Folder,"perfil.dat.*.ilegible").Any()&&
            !new[]{"auth","providers"}.Select(d=>Path.Combine(root,d)).Any(d=>Directory.Exists(d)&&Directory.EnumerateFiles(d).Any()))
            profile.Options.OnboardingStatus=FirstRunStatus.Pending;
        return profile;
    }
    private readonly object writes=new();
    private long version,saved,eraseThrough;
    private sealed record PendingWrite(Profile Value,long Sequence,TaskCompletionSource<bool> Completion);
    private readonly object scheduling=new();
    private PendingWrite? latest;
    private bool writing;
    private void WriteNext()
    {
        while(true)
        {
            PendingWrite pending;
            lock(scheduling)
            {
                if(latest==null){writing=false;return;}
                pending=latest;
                latest=null;
            }
            try{Commit(pending.Value,pending.Sequence);pending.Completion.TrySetResult(true);}
            catch(Exception error){pending.Completion.TrySetException(error);}
        }
    }
    public Task SaveAsync(bool forgetPrevious=false)
    {
        var snapshot=Data.Snapshot();
        long sequence=Interlocked.Increment(ref version);
        if(forgetPrevious)Interlocked.Exchange(ref eraseThrough,sequence);
        // A later snapshot includes prior mutations. Coalesce waiting saves and acknowledge them only after commit.
        lock(scheduling)
        {
            var done=latest?.Completion??new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            if(latest==null||sequence>latest.Sequence)latest=new(snapshot,sequence,done);
            if(!writing){writing=true;_=Task.Run(WriteNext);}
            return done.Task;
        }
    }
    public void Save(bool forgetPrevious = false)
    {
        long sequence=Interlocked.Increment(ref version);
        if(forgetPrevious)Interlocked.Exchange(ref eraseThrough,sequence);
        Commit(Data,sequence);
    }
    private void Commit(Profile snapshot,long sequence)
    {
        lock(writes)
        {
            if(sequence<=saved)return;
            byte[] raw=JsonSerializer.SerializeToUtf8Bytes(snapshot);
            byte[] bytes;
            try{bytes=ProtectedData.Protect(raw,null,DataProtectionScope.CurrentUser);}
            finally{CryptographicOperations.ZeroMemory(raw);}
            string temp=path+".tmp";
            using(var file=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None,16384,FileOptions.WriteThrough))
            {
                file.Write(bytes);file.Flush(true);
            }
            bool forget=Interlocked.Read(ref eraseThrough)>saved;
            if(File.Exists(path))File.Replace(temp,path,forget?null:path+".respaldo");
            else File.Move(temp,path);
            if(forget)File.Delete(path+".respaldo");
            saved=sequence;
        }
    }
}

internal static class TextUtil
{
    public static string Key(string value) => string.Concat(value.ToLowerInvariant()
        .Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark))
        .Normalize().Trim();

    public static string Limit(this string text, int count) =>
        text.Length <= count ? text : text[..Math.Max(0, count - 1)] + "…";

    public static string Simple(string raw)
    {
        var clean = Regex.Replace(raw.Trim(), @"(?i)(?:^|(?<=\s))(?:eh+|em+|mmm+|uh+|umm+)[, ]+(?=\S)", "");
        clean = Regex.Replace(clean, @"[ \t]+([,.;!?])", "$1");
        return Regex.Replace(clean, @"[ \t]{2,}", " ").Trim();
    }

    public static string PhraseTime(DateTime when) => when.Date == DateTime.Today
        ? when.ToString("HH:mm") : when.ToString("dd MMM · HH:mm", CultureInfo.GetCultureInfo("es-PE"));
}
