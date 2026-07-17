using System.Diagnostics;
using System.Collections;
using System.Runtime.InteropServices;

namespace Wingman.Sandbox;

public static class ProcessIsolation
{
    public static ProcessStartInfo CreateIsolatedStartInfo(string fileName, string arguments, string workingDirectory)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        var keysToRemove = new List<string>();
        foreach (DictionaryEntry envVar in psi.EnvironmentVariables)
        {
            var key = envVar.Key.ToString()?.ToUpperInvariant() ?? string.Empty;
            if (key.Contains("KEY") || key.Contains("TOKEN") || key.Contains("SECRET") || 
                key.Contains("PASSWORD") || key.Contains("API"))
            {
                keysToRemove.Add(envVar.Key.ToString()!);
            }
        }
        
        foreach (var key in keysToRemove)
        {
            psi.EnvironmentVariables.Remove(key);
        }

        return psi;
    }

    public static void ApplyMemoryLimit(Process process, long bytesLimit)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            try
            {
                process.MaxWorkingSet = (IntPtr)bytesLimit;
            }
            catch
            {
                // Ignore if not supported or access denied
            }
        }
    }
}
