using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Win32;

namespace ThoseIdles.Launcher.Services;

/// <summary>
/// Detecta o Microsoft Edge WebView2 Runtime pelo Registro do Windows (sem precisar da DLL do WebView2 no launcher)
/// e, se faltar, baixa e instala o Evergreen Bootstrapper oficial da Microsoft conferindo a assinatura Authenticode.
/// </summary>
public static class WebView2Checker
{
    private const string ClientGuid = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";
    public const string BootstrapperUrl = "https://go.microsoft.com/fwlink/p/?LinkId=2124703";
    public const string ManualPage = "https://developer.microsoft.com/microsoft-edge/webview2/";

    public static string? GetInstalledVersion()
    {
        var keys = new (RegistryKey Hive, string Path)[]
        {
            (Registry.LocalMachine, $@"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\{ClientGuid}"),
            (Registry.LocalMachine, $@"SOFTWARE\Microsoft\EdgeUpdate\Clients\{ClientGuid}"),
            (Registry.CurrentUser, $@"Software\Microsoft\EdgeUpdate\Clients\{ClientGuid}"),
        };

        foreach (var (hive, path) in keys)
        {
            try
            {
                using var k = hive.OpenSubKey(path);
                var pv = k?.GetValue("pv") as string;
                if (!string.IsNullOrWhiteSpace(pv) && pv != "0.0.0.0")
                    return pv;
            }
            catch { }
        }
        return null;
    }

    public static async Task<(bool Ok, string Message)> InstallAsync(IProgress<string>? progress, CancellationToken ct)
    {
        var file = Path.Combine(Path.GetTempPath(), $"ThoseIdles-WebView2Setup-{Environment.ProcessId}.exe");
        try
        {
            progress?.Report("Baixando instalador oficial do WebView2 (Microsoft)…");
            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(3) })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd($"ThoseIdlesLauncher/{ReleaseService.LauncherVersion}");
                var bytes = await http.GetByteArrayAsync(BootstrapperUrl, ct);
                await File.WriteAllBytesAsync(file, bytes, ct);
            }

            progress?.Report("Verificando assinatura digital da Microsoft…");
            if (!IsSignedByMicrosoft(file, out var why))
                return (false, $"Assinatura digital inválida ({why}).");

            progress?.Report("Instalando WebView2 Runtime (pode levar 1–2 min)…");
            using var p = Process.Start(new ProcessStartInfo(file, "/silent /install")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            }) ?? throw new InvalidOperationException("Não foi possível iniciar o instalador do WebView2.");

            await p.WaitForExitAsync(ct).WaitAsync(TimeSpan.FromMinutes(15), ct);
            LauncherLog.Info($"Instalador do WebView2 finalizou (código {p.ExitCode}).");

            var ver = GetInstalledVersion();
            return ver is not null
                ? (true, $"WebView2 {ver} instalado.")
                : (false, $"Instalador terminou (código {p.ExitCode}), mas o WebView2 não foi detectado.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return (false, "Instalação do WebView2 cancelada.");
        }
        catch (Exception ex)
        {
            LauncherLog.Warn($"Falha ao instalar WebView2: {ex.Message}");
            return (false, ex.Message);
        }
        finally
        {
            try { if (File.Exists(file)) File.Delete(file); } catch { }
        }
    }

    private static bool IsSignedByMicrosoft(string path, out string why)
    {
        if (!VerifyTrust(path, out var code)) { why = $"código 0x{code:X8}"; return false; }
        try
        {
#pragma warning disable SYSLIB0057
            using var cert = new X509Certificate2(X509Certificate.CreateFromSignedFile(path));
#pragma warning restore SYSLIB0057
            if (!cert.Subject.Contains("O=Microsoft Corporation", StringComparison.Ordinal))
            {
                why = $"assinante inesperado ({cert.Subject})";
                return false;
            }
            why = "ok";
            return true;
        }
        catch (Exception ex) { why = ex.Message; return false; }
    }

    private static readonly Guid WintrustActionGenericVerifyV2 = new("00AAC56B-CD44-11d0-8CC2-00C04FC295EE");

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WINTRUST_FILE_INFO
    {
        public uint cbStruct;
        public string pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINTRUST_DATA
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false, CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(IntPtr hwnd, [MarshalAs(UnmanagedType.LPStruct)] Guid pgActionID, ref WINTRUST_DATA pWVTData);

    private static bool VerifyTrust(string path, out int code)
    {
        var fileInfo = new WINTRUST_FILE_INFO { cbStruct = (uint)Marshal.SizeOf<WINTRUST_FILE_INFO>(), pcwszFilePath = path };
        var pFile = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_FILE_INFO>());
        try
        {
            Marshal.StructureToPtr(fileInfo, pFile, false);
            var data = new WINTRUST_DATA
            {
                cbStruct = (uint)Marshal.SizeOf<WINTRUST_DATA>(),
                dwUIChoice = 2,
                fdwRevocationChecks = 0,
                dwUnionChoice = 1,
                pFile = pFile,
                dwStateAction = 0,
                dwProvFlags = 0x00000040,
            };
            code = WinVerifyTrust(IntPtr.Zero, WintrustActionGenericVerifyV2, ref data);
            return code == 0;
        }
        finally
        {
            Marshal.DestroyStructure<WINTRUST_FILE_INFO>(pFile);
            Marshal.FreeHGlobal(pFile);
        }
    }
}
