using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Win32.SafeHandles;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Ntools.Tests
{
    [TestClass]
    [DoNotParallelize]
    public class LauncherTests
    {
        private const string ExcecutableToLaunch = "LauncherTest.exe";

        [TestMethod]
        public void ProcessTestRobocopy()
        {
            // Arrange
            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System),
                    FileName = "robocopy.exe",
                    Arguments = "/?",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = false,
                    UseShellExecute = false
                }
            };

            // Act
            var result = process.LockStart(true);

            // Assert
            Assert.AreEqual(16, result.Code);
            Assert.IsGreaterThan(100, result.Output.Count);
        }

        [TestMethod]
        public void LaunchInThreadTest()
        {
            var result = Ntools.Launcher.LaunchInThread(
                           workingDir: Directory.GetCurrentDirectory(),
                           fileName: ExcecutableToLaunch,
                           arguments: "pass"
                           );
            Assert.AreEqual(0, result.Code);
            Assert.AreEqual("Success", result.Output[0]);

            result = Ntools.Launcher.LaunchInThread(
               workingDir: Directory.GetCurrentDirectory(),
               fileName: "test1.exe",
               arguments: "fail"
               );
            Assert.AreEqual(int.MinValue, result.Code);
            Assert.Contains("not found", result.Output[0]);
        }

        [TestMethod]
        public void LockStarPassTest()
        {
            // Arrange
            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    WorkingDirectory = Directory.GetCurrentDirectory(),
                    FileName = ExcecutableToLaunch,
                    Arguments = "pass",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = false
                }
            };

            // Act
            var result = process.LockStart(true);

            // Assert
            Assert.AreEqual(0, result.Code);
            Assert.HasCount(2, result.Output);
            Assert.Contains("pass", result.GetFirstOutput());
        }

        [TestMethod]
        public void LockStartResolvesExecutableFromPath()
        {
            var systemDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
            var workingDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workingDirectory);

            try
            {
                var process = new Process
                {
                    StartInfo = new ProcessStartInfo
                    {
                        WorkingDirectory = workingDirectory,
                        FileName = "cmd",
                        Arguments = "/c exit 0",
                        RedirectStandardOutput = true,
                        RedirectStandardError = true,
                        UseShellExecute = false
                    }
                };
                process.StartInfo.Environment["PATH"] = systemDirectory;

                var result = process.LockStart(false);

                Assert.AreEqual(0, result.Code, string.Join(Environment.NewLine, result.Output));
                Assert.IsTrue(string.Equals(
                    Path.Combine(systemDirectory, "cmd.exe"),
                    process.StartInfo.FileName,
                    StringComparison.OrdinalIgnoreCase));
            }
            finally
            {
                Directory.Delete(workingDirectory, recursive: true);
            }
        }

        [TestMethod]
        [DataRow(false, false)]
        [DataRow(false, true)]
        [DataRow(true, false)]
        public void StartsInstalledPowerShellExecutionAlias(bool verifySignature, bool resolveFromPath)
        {
            var alias = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft", "WindowsApps", "Microsoft.PowerShell_8wekyb3d8bbwe", "pwsh.exe");
            if (!OperatingSystem.IsWindows() || !File.Exists(alias))
            {
                Assert.Inconclusive("The Microsoft PowerShell app execution alias is not installed.");
            }

            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System),
                    FileName = resolveFromPath ? "pwsh.exe" : alias,
                    Arguments = "-NoLogo -NoProfile -NonInteractive -Command \"try { $f = [IO.File]::Open([Environment]::ProcessPath, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::None); $f.Dispose(); exit 23 } catch [IO.IOException] { [Console]::Write('target-locked') }\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false
                }
            };
            if (resolveFromPath)
            {
                process.StartInfo.Environment["PATH"] = Path.GetDirectoryName(alias);
            }

            var result = verifySignature ? process.LockVerifyStart(false) : process.LockStart(false);

            Assert.AreEqual(0, result.Code, string.Join(Environment.NewLine, result.Output));
            Assert.AreEqual("target-locked", result.GetFirstOutput());
            Assert.AreNotEqual(alias, process.StartInfo.FileName, ignoreCase: true);
            Assert.IsTrue(File.Exists(process.StartInfo.FileName));
        }

        [TestMethod]
        public async Task PreventsExecutionAliasReplacementWhileProcessRuns()
        {
            var alias = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Microsoft", "WindowsApps", "Microsoft.PowerShell_8wekyb3d8bbwe", "pwsh.exe");
            if (!OperatingSystem.IsWindows() || !File.Exists(alias))
            {
                Assert.Inconclusive("The Microsoft PowerShell app execution alias is not installed.");
            }

            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System),
                    FileName = alias,
                    Arguments = "-NoLogo -NoProfile -NonInteractive -Command \"Start-Sleep -Seconds 3\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false
                }
            };
            var launch = Task.Run(() => process.LockStart(false));
            Assert.IsTrue(SpinWait.SpinUntil(() =>
            {
                try { return process.Id > 0; }
                catch (InvalidOperationException) { return false; }
            }, TimeSpan.FromSeconds(5)), "The process did not start.");

            using var handle = OpenReparsePointForDeletion(alias, 0x10000, FileShare.ReadWrite | FileShare.Delete,
                IntPtr.Zero, FileMode.Open, 0x00200000, IntPtr.Zero);
            var error = Marshal.GetLastWin32Error();
            var result = await launch;

            Assert.IsTrue(handle.IsInvalid, "The alias should not be replaceable while the target runs.");
            Assert.AreEqual(32, error, "Opening the alias should fail with a sharing violation.");
            Assert.AreEqual(0, result.Code, string.Join(Environment.NewLine, result.Output));
        }

        [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle OpenReparsePointForDeletion(
            string path, uint access, FileShare share, IntPtr security, FileMode mode, uint flags, IntPtr template);

        [TestMethod]
        public void LockStartFailTest()
        {
            // Arrange
            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    WorkingDirectory = Directory.GetCurrentDirectory(),
                    FileName = ExcecutableToLaunch,
                    Arguments = "fail",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = false
                }
            };

            // Act
            var result = process.LockStart(true);

            // Assert
            Assert.AreEqual(-100, result.Code);
            Assert.HasCount(5, result.Output);
            Assert.Contains("fail", result.Output);
            Assert.Contains("error", result.Output);
            Assert.Contains("rejected", result.Output);
        }

        [TestMethod()]
        public void LockVerifyStartTest()
        {
            // Arrange
            var process = new Process();
            process.StartInfo.WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System);
            process.StartInfo.FileName = $"robocopy.exe";  // must be path rooted
            process.StartInfo.Arguments = "/?";
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.RedirectStandardError = true;
            process.StartInfo.WindowStyle = ProcessWindowStyle.Hidden;
            process.StartInfo.CreateNoWindow = false;

            var verbose = false;
   
            // Act
            var result = process.LockVerifyStart(verbose);


            Console.WriteLine($"Output: {result.GetFirstOutput()}");
            // Assert
            Assert.AreEqual(-1, result.Code);
            Assert.Contains("is not digitally signed", result.GetFirstOutput());
        }

        [TestMethod]
        public void LockStartWithDirectoryNotExist()
        {
            // Arrange
            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    WorkingDirectory = @"C:\DoesNotExist",
                    FileName = $"robocopy.exe",
                    Arguments = "/?",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = false
                }
            };
            var verbose = true;

            // Act with LockVerifyStart
            Console.WriteLine("LockVerifyStart");
            var result = process.LockVerifyStart(verbose);

            Console.WriteLine($"Output: {result.GetFirstOutput()}");

            // Assert
            Assert.AreEqual(-1, result.Code);

            // Act with LockVerifyStart
            Console.WriteLine("LockStart");
            result = process.LockVerifyStart(verbose);

            Console.WriteLine($"Output: {result.GetFirstOutput()}");

            // Assert
            Assert.AreEqual(-1, result.Code);
        }

        [TestMethod]
        public void LockStartWithFileNotExist()
        {
            // Arrange
            var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.System),
                    FileName = $"DoesNotExist.exe",
                    Arguments = "/?",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                    CreateNoWindow = false
                }
            };
            var verbose = true;

            // Act
            Console.WriteLine("LockVerifyStart");
            var result = process.LockVerifyStart(verbose);

            Console.WriteLine($"Output: {result.GetFirstOutput()}");

            // Assert
            Assert.AreEqual(-1, result.Code);

            // Act with LockVerifyStart
            Console.WriteLine("LockStart");
            result = process.LockVerifyStart(verbose);

            Console.WriteLine($"Output: {result.GetFirstOutput()}");

            // Assert
            Assert.AreEqual(-1, result.Code);
        }
    }
}