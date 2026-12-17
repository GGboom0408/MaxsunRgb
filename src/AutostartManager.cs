using System;
using System.Diagnostics;

namespace MaxsunRgb
{
    public sealed class AutostartResult
    {
        public bool Success;
        public bool Enabled;
        public string Message;
    }

    /// <summary>
    /// Logon task with highest privileges, matching the manifest. The tray
    /// launch therefore does not show a UAC prompt for users in Administrators.
    /// </summary>
    public static class AutostartManager
    {
        public const string TaskName = "MaxsunRgbAutostart";

        private static string RunCapture(string fileName, string arguments, out int exitCode)
        {
            exitCode = -1;
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(fileName, arguments);
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.RedirectStandardOutput = true;
                info.RedirectStandardError = true;
                using (Process process = Process.Start(info))
                {
                    string stdout = process.StandardOutput.ReadToEnd();
                    string stderr = process.StandardError.ReadToEnd();
                    if (!process.WaitForExit(20000))
                    {
                        try { process.Kill(); } catch { }
                        return "系统命令响应超时";
                    }
                    exitCode = process.ExitCode;
                    return (stdout + " " + stderr).Trim();
                }
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        public static bool IsEnabled()
        {
            int code;
            RunCapture("schtasks.exe", "/query /tn \"" + TaskName + "\"", out code);
            return code == 0;
        }

        public static AutostartResult Toggle()
        {
            AutostartResult result = new AutostartResult();
            if (IsEnabled())
            {
                int deleteCode;
                string deleteOutput = RunCapture("schtasks.exe", "/delete /tn \"" + TaskName + "\" /f", out deleteCode);
                result.Enabled = IsEnabled();
                result.Success = deleteCode == 0 && !result.Enabled;
                result.Message = result.Success ? "已关闭开机自启。" : "关闭开机自启失败：" + deleteOutput;
                return result;
            }

            string exe = System.Windows.Forms.Application.ExecutablePath;
            string quotedPath = "\\\"" + exe + "\\\" --tray";
            int createCode;
            string createOutput = RunCapture("schtasks.exe",
                "/create /tn \"" + TaskName + "\" /tr \"" + quotedPath + "\" /sc onlogon /rl highest /f",
                out createCode);
            string failure = createOutput;
            if (createCode != 0)
            {
                // Fallback with literal quoting for paths containing spaces or apostrophes.
                string script =
                    "-NoProfile -ExecutionPolicy Bypass -Command \"" +
                    "$a=New-ScheduledTaskAction -Execute '" + exe.Replace("'", "''") + "' -Argument '--tray';" +
                    "$t=New-ScheduledTaskTrigger -AtLogOn;" +
                    "$p=New-ScheduledTaskPrincipal -UserId $env:USERNAME -LogonType Interactive -RunLevel Highest;" +
                    "Register-ScheduledTask -TaskName '" + TaskName + "' -Action $a -Trigger $t -Principal $p -Force | Out-Null\"";
                string fallbackOutput = RunCapture("powershell.exe", script, out createCode);
                failure = (failure + " | " + fallbackOutput).Trim();
            }

            result.Enabled = createCode == 0 && IsEnabled();
            result.Success = result.Enabled;
            result.Message = result.Success
                ? "已设置开机自启：登录后静默启动到托盘。"
                : "设置开机自启失败（" + createCode + "）：" + failure;
            return result;
        }
    }
}
