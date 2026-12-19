using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Windows;

namespace KeyFlow.App.Services;

public static class AdminHelper
{
    public static bool IsElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static bool TryRestartElevated(string dataDirectory, out string error)
    {
        error = "";
        try
        {
            string? exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe) || !File.Exists(exe))
            {
                error = "找不到当前程序路径，无法自动重启。";
                return false;
            }
            var start = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = $"--data-dir \"{dataDirectory}\"",
                UseShellExecute = true,
                Verb = "runas"
            };
            Process.Start(start);
            Application.Current.Shutdown();
            return true;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            error = "已取消管理员授权。";
            return false;
        }
        catch (Exception ex)
        {
            error = $"无法以管理员身份重启：{ex.Message}";
            return false;
        }
    }
}
