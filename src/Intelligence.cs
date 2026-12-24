using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Orbita;

internal static class Engines
{
    public static string Root { get; set; } = AppContext.BaseDirectory;
    internal static int Budget(int requested)=>Math.Clamp(requested,1,Math.Clamp(Environment.ProcessorCount-1,1,4));
    public static string Core => Path.Combine(Root, "motores", "mente", "llama-server.exe");
    public static string Speech => Path.Combine(Root, "motores", "voz", "whisper-cli.exe");
    public static long BrainPeak { get; private set; }
    public static long SpeechPeak { get; private set; }
    public static void Measure(Process? proc,bool speech)
    {
        if(proc==null)return;
        try
        {
            proc.Refresh();
            if(proc.HasExited)return;
            if(speech)SpeechPeak=Math.Max(SpeechPeak,proc.PeakWorkingSet64);
            else BrainPeak=Math.Max(BrainPeak,proc.PeakWorkingSet64);
        }
        catch(Exception ex) when(ex is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException){}
    }
    public static string Model(string name) => Path.Combine(Root, "modelos", name);
    public static string[] Required => [Core, Speech, Model("voz.bin"), Model("rapido.bin"), Model("mente.gguf"), Model("vision.gguf")];

    // Keep native inference processes tied to the lifetime of this application.
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateJobObject(nint attributes, string? name);
    [DllImport("kernel32.dll")]
    private static extern bool SetInformationJobObject(nint job, int type, nint info, uint size);
    [DllImport("kernel32.dll")]
    private static extern bool AssignProcessToJobObject(nint job, nint process);
    private static readonly Lazy<nint> Job = new(() =>
    {
        nint job = CreateJobObject(0, null);
        const int bytes = 144; // JOBOBJECT_EXTENDED_LIMIT_INFORMATION, x64
        var ptr = Marshal.AllocHGlobal(bytes);
        try
        {
            Marshal.Copy(new byte[bytes], 0, ptr, bytes);
            Marshal.WriteInt32(ptr, 16, 0x2000);
            return SetInformationJobObject(job, 9, ptr, bytes) ? job : 0;
        }
        finally { Marshal.FreeHGlobal(ptr); }
    });
    public static ProcessStartInfo Info(string exe, params string[] args)
    {
        if (!File.Exists(exe)) throw new FileNotFoundException("Falta el motor " + Path.GetFileName(exe));
        var psi = new ProcessStartInfo(exe) {
            UseShellExecute = false, CreateNoWindow = true, WindowStyle=ProcessWindowStyle.Hidden, WorkingDirectory = Path.GetDirectoryName(exe)!,
            RedirectStandardError = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8
        };
        foreach (var arg in args) psi.ArgumentList.Add(arg);
        return psi;
    }
    public static Process Start(ProcessStartInfo psi)
    {
        var proc = Process.Start(psi) ?? throw new InvalidOperationException("No se pudo iniciar el motor local.");
        try
        {
            if (Job.Value != 0) AssignProcessToJobObject(Job.Value, proc.Handle);
            proc.PriorityClass = ProcessPriorityClass.BelowNormal;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        return proc;
    }
    public static void Stop(Process? process)
    {
        if (process == null) return;
        try { if (!process.HasExited) process.Kill(true); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }
}

