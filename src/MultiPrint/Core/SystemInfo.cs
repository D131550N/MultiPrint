using System;
using Microsoft.Win32;

namespace MultiPrint.Core
{
    /// <summary>Windows and .NET versions in words, for the About window and the support text.</summary>
    internal static class SystemInfo
    {
        public static bool Is64BitWindows
        {
            get
            {
                // A 32-bit process on 64-bit Windows sees PROCESSOR_ARCHITEW6432.
                return IntPtr.Size == 8 || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITEW6432"));
            }
        }

        /// <summary>For example "Windows 11 24H2 (build 26100.2033, 64 bits)" or "Windows 7 Service Pack 1 (build 7601, 64 bits)".</summary>
        public static string WindowsDescription()
        {
            try
            {
                Version version = Environment.OSVersion.Version;
                int major = version.Major, minor = version.Minor, build = version.Build, revision = -1;
                string release = null, product = null, installation = null;

                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                {
                    if (key != null)
                    {
                        // Windows 10 and later report 6.2 to programs not marked for them; the registry tells the truth.
                        object majorValue = key.GetValue("CurrentMajorVersionNumber");
                        if (majorValue is int)
                        {
                            major = (int)majorValue;
                            object minorValue = key.GetValue("CurrentMinorVersionNumber");
                            minor = minorValue is int ? (int)minorValue : 0;
                        }

                        int number;
                        if (int.TryParse(key.GetValue("CurrentBuildNumber") as string, out number))
                            build = number;
                        object ubr = key.GetValue("UBR");
                        if (ubr is int)
                            revision = (int)ubr;
                        release = key.GetValue("DisplayVersion") as string ?? key.GetValue("ReleaseId") as string;
                        product = key.GetValue("ProductName") as string;
                        installation = key.GetValue("InstallationType") as string;
                    }
                }

                string name;
                if (string.Equals(installation, "Server", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(product))
                    name = product; // "Windows Server 2025 Datacenter"
                else if (major == 10)
                    name = build >= 22000 ? "Windows 11" : "Windows 10"; // ProductName says "Windows 10" on Windows 11 too
                else if (major == 6 && minor == 3)
                    name = "Windows 8.1";
                else if (major == 6 && minor == 2)
                    name = "Windows 8";
                else if (major == 6 && minor == 1)
                    name = "Windows 7";
                else
                    name = !string.IsNullOrEmpty(product) ? product : "Windows " + major + "." + minor;

                if (major >= 10 && !string.IsNullOrEmpty(release))
                    name += " " + release;
                else if (!string.IsNullOrEmpty(Environment.OSVersion.ServicePack))
                    name += " " + Environment.OSVersion.ServicePack;

                return name + " (build " + build + (revision >= 0 ? "." + revision : string.Empty) + ", " + (Is64BitWindows ? "64" : "32") + " bits)";
            }
            catch (Exception)
            {
                return Environment.OSVersion.VersionString;
            }
        }

        /// <summary>For example ".NET Framework 4.8.1 (64 bits)".</summary>
        public static string DotNetDescription()
        {
            string bits = IntPtr.Size == 8 ? "64 bits" : "32 bits";
            if (Environment.Version.Major < 4)
                return ".NET Framework 3.5 (" + bits + ")";

            string framework = "4.0";
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full"))
                {
                    object value = key != null ? key.GetValue("Release") : null;
                    if (value is int)
                        framework = FrameworkFromRelease((int)value);
                }
            }
            catch (Exception)
            {
                // Keep "4.0".
            }

            return ".NET Framework " + framework + " (" + bits + ")";
        }

        /// <summary>The documented "Release" values of .NET Framework 4.5 and later.</summary>
        private static string FrameworkFromRelease(int release)
        {
            if (release >= 533320) return "4.8.1";
            if (release >= 528040) return "4.8";
            if (release >= 461808) return "4.7.2";
            if (release >= 461308) return "4.7.1";
            if (release >= 460798) return "4.7";
            if (release >= 394802) return "4.6.2";
            if (release >= 394254) return "4.6.1";
            if (release >= 393295) return "4.6";
            if (release >= 379893) return "4.5.2";
            if (release >= 378675) return "4.5.1";
            if (release >= 378389) return "4.5";
            return "4.0";
        }
    }
}
