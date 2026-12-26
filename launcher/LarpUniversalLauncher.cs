// ============================================================================
// LarpUniversalLauncher.cs — Daru Launcher (Bloodborne x GTA 6 Edition)
// Forked from AMER by Moriz Brasco
// Native C# WinForms (.NET 4.8, 0 WebView2/Electron, single .exe)
// Clean gamer-first UX: Play, Setup, Settings (Auto-Save), Logs
// ============================================================================
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Daru Launcher")]
[assembly: AssemblyProduct("Daru Launcher")]
[assembly: AssemblyVersion("1.2.1.0")]
[assembly: AssemblyFileVersion("1.2.1.0")]

namespace DaruLauncher
{
    static class Program
    {
        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main()
        {
            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new LauncherForm());
        }
    }

    // ========================================================================
    // Native Win32 / DXGI / DWM Interop
    // ========================================================================
    static class NativeApi
    {
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        // Hides every visible top-level window of process `pid` (the game window of a
        // Compile Shaders run). Returns how many were hidden this call.
        public static int HideProcessWindows(int pid)
        {
            int hidden = 0;
            try
            {
                EnumWindows((h, l) =>
                {
                    uint owner;
                    GetWindowThreadProcessId(h, out owner);
                    if (owner == (uint)pid && IsWindowVisible(h)) { ShowWindow(h, 0 /* SW_HIDE */); hidden++; }
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
            return hidden;
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hWnd, string pszSubAppName, string pszSubIdList);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        [DllImport("user32.dll")]
        public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public static void SetTitleBarTheme(IntPtr hwnd, bool dark)
        {
            if (hwnd == IntPtr.Zero) return;
            int val = dark ? 1 : 0;
            try
            {
                if (DwmSetWindowAttribute(hwnd, 20, ref val, sizeof(int)) != 0)
                    DwmSetWindowAttribute(hwnd, 19, ref val, sizeof(int));
            }
            catch { }
        }

        public static void SetDarkScrollbar(IntPtr hwnd, bool dark)
        {
            if (hwnd == IntPtr.Zero) return;
            try { SetWindowTheme(hwnd, dark ? "DarkMode_Explorer" : "Explorer", null); } catch { }
        }

        public static void SetCueBanner(TextBox tb, string placeholder)
        {
            if (tb == null || !tb.IsHandleCreated) return;
            try { SendMessage(tb.Handle, 0x1501, (IntPtr)1, placeholder); } catch { }
        }

        [DllImport("kernel32.dll")]
        private static extern bool SetProcessWorkingSetSize(IntPtr proc, IntPtr min, IntPtr max);

        public static void TrimWorkingSet()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, (IntPtr)(-1), (IntPtr)(-1));
            }
            catch { }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct MEMORYSTATUSEX
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);

        public static MEMORYSTATUSEX GetMemoryStatus()
        {
            MEMORYSTATUSEX ms = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX)) };
            GlobalMemoryStatusEx(ref ms);
            return ms;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct DEVMODEW
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
            public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
            public uint dmFields;
            public int dmPositionX, dmPositionY;
            public uint dmDisplayOrientation, dmDisplayFixedOutput;
            public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
            public ushort dmLogPixels;
            public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
            public uint dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettingsW(string lpszDeviceName, int iModeNum, ref DEVMODEW lpDevMode);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int ChangeDisplaySettingsExW(string lpszDeviceName, ref DEVMODEW lpDevMode, IntPtr hwnd, uint dwflags, IntPtr lParam);

        public static int GetCurrentHz()
        {
            DEVMODEW dm = new DEVMODEW { dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODEW)) };
            return EnumDisplaySettingsW(null, -1, ref dm) ? (int)dm.dmDisplayFrequency : 60;
        }

        public static Size GetCurrentResolution()
        {
            DEVMODEW dm = new DEVMODEW { dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODEW)) };
            if (EnumDisplaySettingsW(null, -1, ref dm) && dm.dmPelsWidth > 0 && dm.dmPelsHeight > 0)
                return new Size((int)dm.dmPelsWidth, (int)dm.dmPelsHeight);
            Rectangle b = Screen.PrimaryScreen.Bounds;
            return new Size(b.Width, b.Height);
        }

        public static bool SetTempHz(uint targetHz)
        {
            DEVMODEW dm = new DEVMODEW { dmSize = (ushort)Marshal.SizeOf(typeof(DEVMODEW)) };
            if (!EnumDisplaySettingsW(null, -1, ref dm)) return false;
            dm.dmDisplayFrequency = targetHz;
            dm.dmFields = 0x00400000;
            return ChangeDisplaySettingsExW(null, ref dm, IntPtr.Zero, 0x00000004, IntPtr.Zero) == 0;
        }

        public static void RestoreDefaultHz()
        {
            DEVMODEW dm = new DEVMODEW();
            ChangeDisplaySettingsExW(null, ref dm, IntPtr.Zero, 0, IntPtr.Zero);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DXGI_ADAPTER_DESC1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
            public uint VendorId, DeviceId, SubSysId, Revision;
            public UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
            public ulong AdapterLuid;
            public uint Flags;
        }

        [DllImport("dxgi.dll")]
        private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int EnumAdapters1Delegate(IntPtr factory, uint index, out IntPtr adapter);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetDesc1Delegate(IntPtr adapter, out DXGI_ADAPTER_DESC1 desc);

        public class GpuInfo
        {
            public string Name = "Unknown GPU";
            public uint VendorId = 0;
            public ulong VramBytes = 0;
            public double VramGB { get { return VramBytes / (1024.0 * 1024.0 * 1024.0); } }
            public bool IsNvidia { get { return VendorId == 0x10DE; } }
            public bool IsAmd { get { return VendorId == 0x1002; } }
            public bool IsIntel { get { return VendorId == 0x8086; } }
            public bool IsNvidiaAdaOrNewer
            {
                get
                {
                    if (!IsNvidia || string.IsNullOrEmpty(Name)) return false;
                    return Regex.IsMatch(Name, @"\bRTX\s*(?:40|50|60)\d{2}\b|\bAda\b|\bBlackwell\b", RegexOptions.IgnoreCase);
                }
            }
            public bool IsGtx16
            {
                get
                {
                    if (!IsNvidia || string.IsNullOrEmpty(Name)) return false;
                    return Regex.IsMatch(Name, @"\bGTX\s*16\d{2}\b", RegexOptions.IgnoreCase);
                }
            }
            public bool IsLegacyNoMesh
            {
                get
                {
                    if (string.IsNullOrEmpty(Name)) return false;
                    if (IsNvidia)
                        return Regex.IsMatch(Name, @"\bGTX\s*(?:9\d{2}|10\d{2})\b|\bGT\s*10\d{2}\b|\bTITAN\s*(?:Xp|X|V)\b|\bQuadro\s*(?:P\d+|M\d+|GV100)\b|\bMX\s*\d{3}\b", RegexOptions.IgnoreCase);
                    if (IsAmd)
                        return Regex.IsMatch(Name, @"\bRX\s*(?:4\d{2}|5\d{2}|5\d{3})\b|\bRadeon\s*(?:VII|Vega)\b", RegexOptions.IgnoreCase);
                    return false;
                }
            }
            public string RecommendedGpuMode
            {
                get
                {
                    // Default Auto always uses original bin\larp.exe; GTX Mode (bin\legacy\larp-legacy.exe) is strictly opt-in.
                    return "Standard (RTX / RX 6000+)";
                }
            }
            public bool Is4GbVram { get { return VramBytes > 0 && VramBytes <= 4800UL * 1024UL * 1024UL; } }
            public bool Is6GbVram { get { return VramBytes > 4800UL * 1024UL * 1024UL && VramBytes <= 6800UL * 1024UL * 1024UL; } }
            public bool IsLowVram { get { return Is4GbVram || Is6GbVram; } }
            public bool IsMidOrLowVram { get { return VramBytes > 0 && VramBytes <= 10800UL * 1024UL * 1024UL; } }
            public string RecommendedVramMode
            {
                get
                {
                    if (Is4GbVram) return "4 GB";
                    if (Is6GbVram) return "6 GB";
                    return "Off";
                }
            }
        }

        private static int GpuAdapterScore(uint vendorId, string name)
        {
            if (string.IsNullOrEmpty(name)) return 0;
            bool isIntegrated = (vendorId == 0x8086 && !Regex.IsMatch(name, @"\bArc\b", RegexOptions.IgnoreCase))
                || (vendorId == 0x1002 && Regex.IsMatch(name, @"Radeon\s*\(TM\)\s*Graphics|\bVega\b|\bAPU\b", RegexOptions.IgnoreCase) && !Regex.IsMatch(name, @"\bRX\b", RegexOptions.IgnoreCase));
            if (isIntegrated) return 0;
            // Prefer RTX / RDNA2+ discrete GPUs over older/iGPU adapters (e.g. 4 GB RTX 3050 vs 4 GB UMA iGPU).
            if ((vendorId == 0x10DE && Regex.IsMatch(name, @"\bRTX\b", RegexOptions.IgnoreCase))
                || (vendorId == 0x1002 && Regex.IsMatch(name, @"\bRX\s*(?:6|7|8|9)\d{3}\b", RegexOptions.IgnoreCase)))
                return 2;
            return 1;
        }

        public static GpuInfo DetectPrimaryGpu()
        {
            GpuInfo best = new GpuInfo();
            int bestScore = -1;
            Guid iidFactory1 = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
            IntPtr factory = IntPtr.Zero;
            try
            {
                if (CreateDXGIFactory1(ref iidFactory1, out factory) != 0 || factory == IntPtr.Zero) return best;
                IntPtr vtbl = Marshal.ReadIntPtr(factory);
                EnumAdapters1Delegate enumAdapters = (EnumAdapters1Delegate)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vtbl, 12 * IntPtr.Size), typeof(EnumAdapters1Delegate));
                for (uint i = 0; i < 16; i++)
                {
                    IntPtr adapter = IntPtr.Zero;
                    if (enumAdapters(factory, i, out adapter) != 0 || adapter == IntPtr.Zero) break;
                    try
                    {
                        IntPtr aVtbl = Marshal.ReadIntPtr(adapter);
                        GetDesc1Delegate getDesc = (GetDesc1Delegate)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(aVtbl, 10 * IntPtr.Size), typeof(GetDesc1Delegate));
                        DXGI_ADAPTER_DESC1 desc;
                        if (getDesc(adapter, out desc) == 0 && (desc.Flags & 2) == 0)
                        {
                            string descName = (desc.Description ?? "GPU").Trim();
                            ulong vram = desc.DedicatedVideoMemory.ToUInt64();
                            int score = GpuAdapterScore(desc.VendorId, descName);
                            bool better = bestScore < 0 || score > bestScore || (score == bestScore && vram > best.VramBytes);
                            if (better && (!string.IsNullOrEmpty(descName) || best.VramBytes == 0))
                            {
                                best.Name = descName.Length > 0 ? descName : "GPU";
                                best.VendorId = desc.VendorId;
                                best.VramBytes = vram;
                                bestScore = score;
                            }
                        }
                    }
                    finally { Marshal.Release(adapter); }
                }
            }
            catch { }
            finally { if (factory != IntPtr.Zero) Marshal.Release(factory); }
            return best;
        }

        public static bool QueryNvidiaDriverVersion(out int major, out string display)
        {
            major = 0;
            display = "";
            try
            {
                using (RegistryKey cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                {
                    if (cls == null) return false;
                    foreach (string sub in cls.GetSubKeyNames())
                    {
                        if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
                        using (RegistryKey k = cls.OpenSubKey(sub))
                        {
                            if (k == null) continue;
                            string desc = k.GetValue("DriverDesc") as string;
                            string ver = k.GetValue("DriverVersion") as string;
                            if (string.IsNullOrEmpty(desc) || string.IsNullOrEmpty(ver) || desc.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) < 0) continue;
                            string digits = new string(ver.Where(char.IsDigit).ToArray());
                            if (digits.Length < 5) continue;
                            string last5 = digits.Substring(digits.Length - 5);
                            if (int.TryParse(last5.Substring(0, 3), out major))
                            {
                                display = last5.Substring(0, 3) + "." + last5.Substring(3, 2);
                                return true;
                            }
                        }
                    }
                }
            }
            catch { }
            return false;
        }
    }

    // ========================================================================
    // Original Daru Palette: Matte Obsidian x Warm Amber/Gold (#F5A623)
    // ========================================================================
    class Palette
    {
        public bool IsDark;
        public Color Bg, BgElevated, Surface, SurfaceHover, Border, BorderStrong;
        public Color Fg, FgMuted, FgSubtle, Accent, AccentHover, AccentLight, AccentDark, AccentFg, Ok, Warn, Danger;

        public static Palette Dark()
        {
            return new Palette
            {
                IsDark = true,
                Bg = Color.FromArgb(13, 15, 20),          // Matte obsidian (#0D0F14)
                BgElevated = Color.FromArgb(20, 23, 32),  // Elevated slate (#141720)
                Surface = Color.FromArgb(27, 32, 44),     // Card surface (#1B202C)
                SurfaceHover = Color.FromArgb(36, 43, 59),// #242B3B
                Border = Color.FromArgb(32, 38, 52),      // Crisp 1px border (#202634)
                BorderStrong = Color.FromArgb(245, 166, 35), // Daru Warm Amber (#F5A623)
                Fg = Color.FromArgb(243, 245, 248),       // #F3F5F8
                FgMuted = Color.FromArgb(172, 180, 196),  // #ACB4C4
                FgSubtle = Color.FromArgb(118, 128, 148), // #768094
                Accent = Color.FromArgb(245, 166, 35),    // Daru Warm Amber (#F5A623)
                AccentHover = Color.FromArgb(255, 185, 70),
                AccentLight = Color.FromArgb(255, 209, 122),
                AccentDark = Color.FromArgb(201, 130, 18),
                AccentFg = Color.FromArgb(13, 15, 20),
                Ok = Color.FromArgb(52, 211, 153),        // Emerald (#34D399)
                Warn = Color.FromArgb(251, 191, 36),      // Amber warn (#FBBF24)
                Danger = Color.FromArgb(248, 113, 113)    // Coral red (#F87171)
            };
        }

        public static Palette Light()
        {
            return new Palette
            {
                IsDark = false,
                Bg = Color.FromArgb(245, 246, 249),
                BgElevated = Color.FromArgb(255, 255, 255),
                Surface = Color.FromArgb(236, 239, 244),
                SurfaceHover = Color.FromArgb(226, 230, 238),
                Border = Color.FromArgb(210, 216, 228),
                BorderStrong = Color.FromArgb(196, 122, 14),
                Fg = Color.FromArgb(18, 22, 30),
                FgMuted = Color.FromArgb(84, 94, 112),
                FgSubtle = Color.FromArgb(132, 142, 160),
                Accent = Color.FromArgb(196, 122, 14),
                AccentHover = Color.FromArgb(218, 138, 18),
                AccentLight = Color.FromArgb(245, 166, 35),
                AccentDark = Color.FromArgb(148, 90, 8),
                AccentFg = Color.FromArgb(255, 255, 255),
                Ok = Color.FromArgb(16, 148, 102),
                Warn = Color.FromArgb(180, 108, 8),
                Danger = Color.FromArgb(210, 48, 62)
            };
        }
    }

    // ========================================================================
    // Verified settings.ini Definitions (matches crates/larp-game/src/settings.rs)
    // ========================================================================
    class SettingDef
    {
        public string Key, Label, About, Category;
        public string[] Choices;
        public SettingDef(string key, string label, string about, string category, string[] choices)
        {
            Key = key; Label = label; About = about; Category = category; Choices = choices;
        }
    }

    static class SettingsCatalog
    {
        private static readonly string[] QUALITY = { "default", "low", "medium", "high", "ultra" };
        private static readonly string[] SWITCH = { "default", "off", "on" };
        private static readonly string[] DIST = { "default", "0.25", "0.5", "0.75", "1", "1.5", "2", "4" };
        private static readonly string[] Z3 = { "default", "0", "1", "2", "3" };

        public static readonly Dictionary<string, string> RenamedKeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "lod_scale", "object_detail_distance" }, { "tex_lod_scale_global", "texture_distance_all" },
            { "tex_lod_scale_mat_high", "texture_distance_high_mat" }, { "tex_lod_scale_mat_med", "texture_distance_medium_mat" },
            { "tex_lod_scale_mat_low", "texture_distance_low_mat" }, { "tex_lod_scale_buildings", "texture_distance_buildings" },
            { "tex_lod_scale_objects", "texture_distance_objects" }, { "tex_lod_scale_hd", "texture_distance_hd_models" },
            { "tex_lod_scale_orphan_hd", "texture_distance_lone_hd" }, { "tex_lod_scale_lod", "texture_distance_distant" },
            { "tex_lod_scale_slod1", "texture_distance_far_1" }, { "tex_lod_scale_slod2", "texture_distance_far_2" },
            { "tex_lod_scale_slod3", "texture_distance_far_3" }, { "tex_lod_scale_slod4", "texture_distance_far_4" },
            { "max_tex_upgrades_per_frame", "texture_upgrades_a_frame" }, { "decoration_resolution_shift", "decoration_texture_shift" },
            { "manual_mip_bias", "texture_level_bias" }, { "ped_max_texture_quality", "people_texture_limit" },
            { "ped_prop_max_texture_quality", "people_props_texture_limit" }, { "vehicle_max_texture_quality", "vehicle_texture_limit" },
            { "weapon_max_texture_quality", "weapon_texture_limit" }
        };

        // Main Graphics tab: clean everyday player settings
        public static readonly SettingDef[] MainGraphicsDefs = new SettingDef[]
        {
            new SettingDef("texture_detail", "Texture Detail", "Lower steps reduce texture VRAM usage.", "Graphics", new[] { "default", "full", "1 level down", "2 levels down" }),
            new SettingDef("directional_shadow_quality", "Sun Shadows", "Primary sunlight shadow quality.", "Graphics", QUALITY),
            new SettingDef("shadow_soft_shadows", "Soft Shadows", "Shadow edge softness.", "Graphics", QUALITY),
            new SettingDef("local_shadow_quality", "Local Shadows", "Shadows from street and interior lights.", "Graphics", QUALITY),
            new SettingDef("global_illumination_quality", "Global Illumination", "Indirect bounced lighting quality.", "Graphics", QUALITY),
            new SettingDef("reflection_quality", "Reflections", "Environment and ray-traced reflections.", "Graphics", QUALITY),
            new SettingDef("volumetrics_quality", "Volumetrics", "Fog, clouds, and light shafts.", "Graphics", QUALITY),
            new SettingDef("water_quality", "Water Quality", "Ocean and water surface rendering.", "Graphics", QUALITY),
            new SettingDef("particle_quality", "Particles", "Smoke, sparks, and weather particles.", "Graphics", QUALITY),
            new SettingDef("object_detail_distance", "Object Detail Distance", "Draw distance for world detail.", "Graphics", DIST),
            new SettingDef("grass_lod", "Grass Distance", "Draw distance for grass foliage.", "Graphics", DIST),
            new SettingDef("motion_blur", "Motion Blur", "Camera and movement motion blur.", "Graphics", SWITCH),
            new SettingDef("crowd_density", "Crowd Density", "Ambient pedestrian spawn density (0%-150%; saves VRAM/CPU on 4-6 GB GPUs).", "Graphics", new[] { "default", "0%", "25%", "40%", "50%", "75%", "100%", "125%", "150%" }),
            new SettingDef("traffic_density", "Traffic Density", "Road and parked vehicle spawn density (0%-150%; saves VRAM/CPU on 4-6 GB GPUs).", "Graphics", new[] { "default", "0%", "25%", "40%", "50%", "75%", "100%", "125%", "150%" }),
            new SettingDef("depth_of_field", "Depth of Field", "Cinematic camera depth of field.", "Graphics", SWITCH),
            new SettingDef("vignette", "Vignette", "Subtle darkened screen corners.", "Graphics", SWITCH),
            new SettingDef("film_grain", "Film Grain", "Subtle cinematic film grain.", "Graphics", SWITCH),
            new SettingDef("chromatic_aberration", "Chromatic Aberration", "Lens edge color fringing.", "Graphics", SWITCH),
            new SettingDef("lens_flares", "Lens Flares", "Sun and bright-light lens flares.", "Graphics", SWITCH),
            new SettingDef("color_filter", "Game Filter", "Built-in cinematic color filter (< 0.2 ms, HUD untouched, no ReShade).", "Graphics", new[] { "default", "Off", "Vice", "Noir", "Sunset", "Bleach", "Clean", "Neon", "Gold" }),
            new SettingDef("color_filter_strength", "Filter Strength", "Blend strength of the active Game Filter.", "Graphics", new[] { "default", "25%", "50%", "75%", "100%" }),
            new SettingDef("filter_vibrance", "Vibrance", "Skin-safe luminance-preserving vibrance (-20% to +40%).", "Graphics", new[] { "default", "-20%", "-10%", "0%", "+10%", "+20%", "+30%", "+40%" }),
            new SettingDef("filter_contrast", "Contrast", "Filmic contrast with highlight/shadow protection.", "Graphics", new[] { "default", "-15%", "-10%", "-5%", "0%", "+5%", "+10%", "+15%", "+20%", "+25%" }),
            new SettingDef("filter_sharpen", "Filter Sharpen", "CAS-lite edge sharpening on scene plane only.", "Graphics", new[] { "default", "off", "0.1", "0.2", "0.3", "0.4", "0.5" }),
            new SettingDef("ray_reconstruction", "DLSS Ray Reconstruction", "Opt-in DLSS RR (requires RTX + bin\\dlss\\nvngx_dlssd.dll).", "Graphics", SWITCH),
            new SettingDef("rr_preset", "DLSS RR Preset", "Ray Reconstruction model preset (F default, E, or D).", "Graphics", new[] { "default", "F", "E", "D" }),
            new SettingDef("exposure", "Exposure (EV)", "Brightness adjustment in stops.", "Graphics", new[] { "default", "-2.0", "-1.5", "-1.0", "-0.75", "-0.5", "-0.25", "0.0", "+0.25", "+0.5", "+0.75", "+1.0", "+1.5", "+2.0" }),
            new SettingDef("gamma", "Gamma", "Display gamma (default 15).", "Graphics", new[] { "default", "0","1","2","3","4","5","6","7","8","9","10","11","12","13","14","15","16","17","18","19","20","21","22","23","24","25","26","27","28","29","30" }),
            new SettingDef("first_person", "First-Person View", "Enable first-person mode (or F7 in-game).", "Graphics", SWITCH),
            new SettingDef("hud_scale", "HUD Scale", "Radar and HUD scale.", "Graphics", new[] { "default", "50%", "75%", "100%", "125%", "150%" }),
            new SettingDef("hud_placement", "HUD Placement", "Radar placement on ultrawide screens.", "Graphics", new[] { "default", "centered", "screen edges" }),
            new SettingDef("language", "In-Game Menu Language", "Language for F10 menu and overlay.", "Graphics", new[] { "default", "en", "de", "fr", "pl", "tr", "zh-CN", "zh-TW", "es", "pt-BR", "ru", "it" })
        };

        // Full Advanced engine settings (searchable & filterable)
        public static readonly SettingDef[] AdvancedGraphicsDefs = new SettingDef[]
        {
            new SettingDef("directional_screen_space_shadow_quality", "Sun Screen-Space Shadows", "Fine contact shadows for sunlight.", "Shadows", Z3),
            new SettingDef("world_height_shadow_quality", "Height-Map Shadows", "Distant terrain shadow quality.", "Shadows", Z3),
            new SettingDef("bvh_quality", "Ray-Tracing BVH Quality", "Ray-tracing acceleration structure detail.", "Shadows", QUALITY),
            new SettingDef("rt_directional_shadows", "Ray-Traced Sun Shadows", "Ray-traced sunlight shadow quality.", "Shadows", QUALITY),
            new SettingDef("rt_local_shadows", "Ray-Traced Local Shadows", "Ray-traced local light shadows.", "Shadows", QUALITY),
            new SettingDef("rt_lod_light_shadows", "Ray-Traced Distant Lights", "Shadows for distant LOD lights.", "Shadows", SWITCH),
            new SettingDef("rt_dynamic_shadows", "Ray-Traced Moving Shadows", "Shadows for moving objects.", "Shadows", SWITCH),
            new SettingDef("shadow_alpha_shadow_quality", "Foliage Shadow Quality", "Shadows through leaves and fences.", "Shadows", QUALITY),
            new SettingDef("shadow_alpha_tinted_shadows", "Tinted Transparent Shadows", "Color-tinted shadows through glass.", "Shadows", SWITCH),
            new SettingDef("shadow_grass_shadows", "Grass Shadows", "Shadows cast by grass.", "Shadows", QUALITY),
            new SettingDef("shadow_long_shadows", "Long Shadows", "Extended sunset/sunrise shadows.", "Shadows", SWITCH),
            new SettingDef("shadow_particle_shadows", "Particle Shadows", "Shadows cast by particles.", "Shadows", SWITCH),

            new SettingDef("lighting_quality", "Lighting Quality", "Overall scene lighting detail.", "Lighting", QUALITY),
            new SettingDef("mirror_quality", "Mirror Quality", "Mirror reflection resolution.", "Lighting", QUALITY),
            new SettingDef("ssro_sample_count", "Screen-Space Samples", "SSRO reflection/occlusion samples.", "Lighting", new[] { "default", "1", "2", "4", "8" }),
            new SettingDef("volumetrics_lighting_quality", "Volumetric Lighting", "Lighting inside fog volumes.", "Lighting", QUALITY),
            new SettingDef("volumetrics_raymarch_resolution_unclamped", "Volumetric Full Resolution", "Unclamped volumetric raymarching.", "Lighting", SWITCH),
            new SettingDef("subsurface_scatter_quality", "Subsurface Scattering", "Skin and foliage light scatter.", "Lighting", QUALITY),
            new SettingDef("alpha_transmission", "Thin Surface Translucency", "Light passing through leaves and cloth.", "Lighting", QUALITY),
            new SettingDef("lens_flares_screen_res_div_exponent", "Lens Flare Resolution Shift", "Higher values use lighter lens flares.", "Lighting", new[] { "default", "0", "1", "2", "3", "4" }),
            new SettingDef("timecycle_quality", "Time-of-Day Quality", "Atmospheric timecycle fidelity.", "Lighting", QUALITY),
            new SettingDef("water_lighting_quality", "Water Lighting", "Lighting and caustics on water.", "Lighting", QUALITY),
            new SettingDef("water_reflection_ssr", "Water SSR", "Screen-space reflections on water.", "Lighting", SWITCH),
            new SettingDef("water_reflection_res_x", "Water Reflection Width", "Planar water reflection width.", "Lighting", new[] { "default", "256", "512", "1024", "2048" }),
            new SettingDef("water_reflection_res_y", "Water Reflection Height", "Planar water reflection height.", "Lighting", new[] { "default", "128", "256", "512", "1024" }),
            new SettingDef("water_simulation_quality", "Water Simulation", "Fluid physics simulation quality.", "Lighting", QUALITY),
            new SettingDef("water_surface_wave_sim_quality", "Water Wave Simulation", "Wave surface simulation detail.", "Lighting", QUALITY),
            new SettingDef("water_tessellation_quality", "Water Tessellation", "Geometric water subdivision.", "Lighting", QUALITY),

            new SettingDef("tree_quality", "Tree Quality", "Tree geometry and shading detail.", "World", QUALITY),
            new SettingDef("tree_tessellation_enabled", "Tree Tessellation", "Hardware tessellation on trees.", "World", SWITCH),
            new SettingDef("imposter_quality", "Imposter Quality", "Distant tree/object stand-ins.", "World", QUALITY),
            new SettingDef("small_cull_threshold", "Small Object Cull Size", "Skip drawing tiny distant objects.", "World", new[] { "default", "0", "0.5", "1", "2", "4" }),
            new SettingDef("tessellation", "Terrain Tessellation", "Global surface tessellation.", "World", QUALITY),
            new SettingDef("deepsurface_quality", "Deep Surface Quality", "Deformable mud, sand, and snow.", "World", QUALITY),
            new SettingDef("decal_quality", "Decal Quality", "Tire marks and bullet impacts.", "World", QUALITY),
            new SettingDef("pom_quality", "Parallax Occlusion", "Surface depth illusion quality.", "World", QUALITY),
            new SettingDef("damage_models_enabled", "Damage Models", "Dynamic vehicle/object deformation.", "World", SWITCH),
            new SettingDef("hair_simulation_quality", "Hair Simulation", "Strand physics quality.", "World", QUALITY),
            new SettingDef("hair_gpu_memory_budget", "Hair Memory Budget", "VRAM tier for hair strands.", "World", QUALITY),
            new SettingDef("fur_display_quality", "Fur Quality", "Fur rendering quality.", "World", QUALITY),
            new SettingDef("vehicle_lod_bias", "Vehicle Detail Bias", "LOD distance bias for vehicles.", "World", new[] { "default", "-1", "-0.5", "0", "0.5", "1" }),
            new SettingDef("vehicle_hd_count", "High-Detail Vehicles", "Max simultaneous HD vehicles.", "World", new[] { "default", "0", "1", "2", "3", "4", "6", "8" }),

            new SettingDef("texture_streaming_quality", "Texture Streaming", "Texture streamer priority.", "Textures", QUALITY),
            new SettingDef("texture_upgrades_a_frame", "Texture Upgrades / Frame", "Max mip upgrades per frame.", "Textures", new[] { "default", "1", "2", "5", "10", "20", "40" }),
            new SettingDef("texture_level_bias", "Texture Mip Bias", "Negative = sharper, positive = softer.", "Textures", new[] { "default", "-2", "-1", "-0.5", "0", "0.5", "1" }),
            new SettingDef("decoration_texture_shift", "Decoration Texture Shift", "Downshift for minor props.", "Textures", Z3),
            new SettingDef("people_texture_limit", "Character Texture Limit", "Max texture quality for NPCs.", "Textures", QUALITY),
            new SettingDef("people_props_texture_limit", "Character Props Limit", "Max texture quality for NPC props.", "Textures", QUALITY),
            new SettingDef("vehicle_texture_limit", "Vehicle Texture Limit", "Max texture quality for vehicles.", "Textures", QUALITY),
            new SettingDef("weapon_texture_limit", "Weapon Texture Limit", "Max texture quality for weapons.", "Textures", QUALITY),
            new SettingDef("texture_distance_all", "Texture Distance: All", "Global texture distance scale.", "Textures", DIST),
            new SettingDef("texture_distance_high_mat", "Texture Distance: High Mat.", "High-detail materials distance.", "Textures", new[] { "default", "0.0625", "0.125", "0.1875", "0.25", "0.375", "0.5", "1" }),
            new SettingDef("texture_distance_medium_mat", "Texture Distance: Med Mat.", "Medium-detail materials distance.", "Textures", new[] { "default", "0.125", "0.25", "0.375", "0.5", "0.75", "1", "2" }),
            new SettingDef("texture_distance_low_mat", "Texture Distance: Low Mat.", "Low-detail materials distance.", "Textures", DIST),
            new SettingDef("texture_distance_buildings", "Texture Distance: Buildings", "Building facade distance.", "Textures", DIST),
            new SettingDef("texture_distance_objects", "Texture Distance: Objects", "World object distance.", "Textures", DIST),
            new SettingDef("texture_distance_hd_models", "Texture Distance: HD Models", "Hero HD model distance.", "Textures", DIST),
            new SettingDef("texture_distance_lone_hd", "Texture Distance: Lone HD", "Standalone HD model distance.", "Textures", DIST),
            new SettingDef("texture_distance_distant", "Texture Distance: Distant", "Distant LOD distance.", "Textures", new[] { "default", "0.5", "1", "1.5", "2", "3", "4", "8" }),
            new SettingDef("texture_distance_far_1", "Texture Distance: Far 1", "Super-LOD tier 1 distance.", "Textures", new[] { "default", "1", "2", "3", "4", "6", "8", "16" }),
            new SettingDef("texture_distance_far_2", "Texture Distance: Far 2", "Super-LOD tier 2 distance.", "Textures", new[] { "default", "2", "4", "6", "8", "12", "16", "32" }),
            new SettingDef("texture_distance_far_3", "Texture Distance: Far 3", "Super-LOD tier 3 distance.", "Textures", new[] { "default", "4", "8", "12", "16", "24", "32", "64" }),
            new SettingDef("texture_distance_far_4", "Texture Distance: Far 4", "Super-LOD tier 4 distance.", "Textures", new[] { "default", "8", "16", "24", "32", "48", "64", "128" }),

            new SettingDef("taa", "Title TAA", "Leave default when using DLSS/FSR.", "Textures", new[] { "default", "0", "1", "2" }),
            new SettingDef("scaling_mode", "Title Render Scale", "Used only when upscaler is Off.", "Textures", new[] { "default", "1/1", "1/2", "2/3", "3/4", "4/5", "5/6", "7/8", "9/10", "11/12", "14/15", "29/30" }),
            new SettingDef("motion_blur_limit", "Motion Blur Limit", "Max motion blur length.", "Textures", new[] { "default", "4", "8", "12", "16", "24", "32" }),
            new SettingDef("motion_blur_scale", "Motion Blur Scale", "Motion blur intensity.", "Textures", new[] { "default", "0.25", "0.5", "0.75", "1", "1.5", "2" }),
            new SettingDef("nvapi_cvv", "NVAPI CPU-Visible VRAM", "For ReBAR NVIDIA GPUs on older Windows.", "Textures", SWITCH),
            new SettingDef("sync_interval", "VSync Interval", "Applies only when FPS cap is 0.", "Textures", new[] { "default", "1", "2", "3", "4" }),
            new SettingDef("async_compute_enabled", "Async Compute", "Title async compute queue.", "Textures", SWITCH),
            new SettingDef("transfer_queues_enabled", "Transfer Queues", "Title dedicated copy queues.", "Textures", SWITCH),
            new SettingDef("vrs_enabled", "Variable-Rate Shading", "Title VRS flag.", "Textures", SWITCH),
            new SettingDef("map_msaa", "Map MSAA", "Pause map anti-aliasing.", "Textures", SWITCH)
        };
    }

    // ========================================================================
    // Clean Launcher Config (daru-config.ini — isolated from AMER)
    // ========================================================================
    class LauncherConfig
    {
        public string Theme = "dark";
        public string GpuMode = "Auto";
        public string Console = "series-s";
        public string FpsCap = "60";
        public string Resolution = "Auto";
        public int PreloadThreads = 0;
        public string CustomResolutions = "";
        public string DisplayMode = "borderless";
        public string Upscaler = "dlss";
        public string UpscalerScale = "0.58";
        public string DlssPreset = "K";
        public string FrameGen = "off";
        public string FrameGenerator = "Auto";
        public string Reflex = "Auto";
        public bool Reflex2 = false;
        public bool DlssRr = false;
        public string DlssRrPreset = "F";
        public string Sharpening = "0.4";
        public string Prompts = "auto";
        public string ControlsMode = "auto";
        public string MouseCamera = "direct";
        public string MapMouse = "full";
        public string ForceAf = "8";
        public string StreamBudget = "Auto";
        public string AfterLaunch = "minimize";

        public bool SkipIntro = true;
        public bool RayTracing = true;
        public string VramMode = "Auto";
        public bool Optimize4GbVram = false;
        public bool Optimize6GbVram = false;
        public bool Force60Hz = false;
        public bool NoTearing = false;
        public bool HdrOutput = false;
        public bool StrictTiledAlias = false;
        public bool DualSense = false;
        public bool Trainer = false;
        public bool HideWelcomeGuide = false;
        public bool GtxMode = false;
        public string GtxCard = "GTX 1650";
        public string GtxVram = "4 GB";
        public string PresetId = "720p-2x";
        public bool RainFix = true;
        public bool LowLatencyFg = true;
        public bool Sm86Enabled = false;
        public bool IncludePrereleases = false;
        public bool AutoSaveBackup = true;
        public string DisabledMods = "";
        public string LastUpdateBackupDir = "";
        public string ConfigVersion = "1.2.1";

        public static string NormalizeVramMode(string v)
        {
            if (string.Equals(v, "4 GB", StringComparison.OrdinalIgnoreCase) || string.Equals(v, "4gb", StringComparison.OrdinalIgnoreCase)) return "4 GB";
            if (string.Equals(v, "936p", StringComparison.OrdinalIgnoreCase)) return "936p";
            if (string.Equals(v, "6 GB", StringComparison.OrdinalIgnoreCase) || string.Equals(v, "6gb", StringComparison.OrdinalIgnoreCase)) return "6 GB";
            if (string.Equals(v, "Off", StringComparison.OrdinalIgnoreCase) || string.Equals(v, "0", StringComparison.OrdinalIgnoreCase)) return "Off";
            return "Auto";
        }

        public static LauncherConfig CreateAutoDefault(NativeApi.GpuInfo gpu, Size nativeRes)
        {
            LauncherConfig c = new LauncherConfig();
            c.Resolution = gpu.IsLowVram ? "1280x720" : string.Format("{0}x{1}", nativeRes.Width, nativeRes.Height);
            if (gpu.IsNvidia && !gpu.IsGtx16 && !gpu.IsLegacyNoMesh)
            {
                c.Upscaler = "dlss";
                c.DlssPreset = gpu.IsLowVram ? "K" : (gpu.IsNvidiaAdaOrNewer ? "M" : "E");
                c.Reflex = gpu.IsLowVram ? "boost" : "Auto";
                c.FrameGenerator = gpu.IsLowVram ? "xess" : "Auto";
            }
            else if (gpu.IsNvidia)
            {
                c.Upscaler = "fsr"; c.DlssPreset = "Default"; c.Reflex = "Auto"; c.FrameGenerator = "Auto";
            }
            else
            {
                c.Upscaler = "fsr"; c.DlssPreset = "Default"; c.Reflex = "off"; c.FrameGenerator = "fsr";
            }
            c.FpsCap = "60";
            c.FrameGen = gpu.IsLowVram ? "2x" : "off";
            c.Sharpening = "off";
            c.ForceAf = gpu.Is6GbVram ? "16" : (gpu.IsLowVram ? "8" : "16");
            c.UpscalerScale = "0.667";
            c.DlssPreset = gpu.IsLowVram ? "L" : c.DlssPreset;
            c.Resolution = gpu.IsLowVram ? "1280x720" : c.Resolution;
            c.PresetId = "720p-2x";
            c.RainFix = true;
            c.LowLatencyFg = true;
            c.AutoSaveBackup = true;
            c.ConfigVersion = "1.2.1";
            c.RayTracing = !gpu.IsGtx16 && !gpu.IsLegacyNoMesh;
            c.VramMode = gpu.Is6GbVram ? "6 GB" : (gpu.Is4GbVram ? "4 GB" : "Auto");
            c.Optimize4GbVram = gpu.Is4GbVram;
            c.Optimize6GbVram = gpu.Is6GbVram;
            return c;
        }

        public static LauncherConfig Load(string path, NativeApi.GpuInfo gpu, Size nativeRes)
        {
            LauncherConfig c = CreateAutoDefault(gpu, nativeRes);
            if (!File.Exists(path)) return c;
            bool hasVramMode = false;
            bool hasGtxMode = false;
            try
            {
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#") || line.StartsWith("[")) continue;
                    int idx = line.IndexOf('=');
                    if (idx <= 0) continue;
                    string k = line.Substring(0, idx).Trim().ToLowerInvariant();
                    string v = line.Substring(idx + 1).Trim();
                    bool b = v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase);
                    switch (k)
                    {
                        case "theme": c.Theme = v; break;
                        case "gpu_mode": c.GpuMode = NormalizeGpuModeConfig(v); break;
                        case "console": c.Console = v; break;
                        case "fps_cap":
                        case "target_fps":
                            if (v == "30" || v == "40" || v == "60") c.FpsCap = v;
                            else if (v.Equals("uncap", StringComparison.OrdinalIgnoreCase) || v == "0" || v == "240" || v == "1000") c.FpsCap = "Uncap";
                            break;
                        case "resolution": c.Resolution = v; break;
                        case "custom_resolutions": c.CustomResolutions = v; break;
                        case "preload_threads":
                            int threads;
                            if (int.TryParse(v, out threads) && threads >= 0 && threads <= Environment.ProcessorCount)
                                c.PreloadThreads = threads;
                            break;
                        case "display_mode": c.DisplayMode = v; break;
                        case "upscaler": c.Upscaler = v; break;
                        case "upscaler_scale": c.UpscalerScale = v; break;
                        case "dlss_preset": c.DlssPreset = v; break;
                        case "frame_gen": c.FrameGen = (v == "off" || v == "2x" || v == "3x" || v == "4x" || v == "5x" || v == "6x") ? v : "off"; break;
                        case "frame_generator": c.FrameGenerator = v; break;
                        case "reflex": c.Reflex = v.Equals("auto", StringComparison.OrdinalIgnoreCase) ? "Auto" : v.ToLowerInvariant(); break;
                        case "reflex2": c.Reflex2 = b; break;
                        case "dlss_rr": c.DlssRr = b; break;
                        case "dlss_rr_preset": c.DlssRrPreset = (v == "D" || v == "E" || v == "F") ? v : "F"; break;
                        case "sharpening": c.Sharpening = (v == "0" ? "off" : (v == "1" ? "0.5" : v)); break;
                        case "prompts": c.Prompts = v; break;
                        case "controls_mode": c.ControlsMode = (v == "mnk" || v == "pad") ? v : "auto"; break;
                        case "mouse_camera": c.MouseCamera = (v == "stick") ? "stick" : "direct"; break;
                        case "map_mouse": c.MapMouse = (v == "wheel" || v == "0") ? v : "full"; break;
                        case "force_af": c.ForceAf = v; break;
                        case "stream_budget": c.StreamBudget = v; break;
                        case "after_launch": c.AfterLaunch = v; break;
                        case "skip_intro": c.SkipIntro = b; break;
                        case "ray_tracing": c.RayTracing = b; break;
                        case "vram_mode": c.VramMode = NormalizeVramMode(v); hasVramMode = true; break;
                        case "optimize_4gb_vram": c.Optimize4GbVram = b; break;
                        case "optimize_6gb_vram": c.Optimize6GbVram = b; break;
                        case "force_60hz": c.Force60Hz = b; break;
                        case "no_tearing": c.NoTearing = b; break;
                        case "hdr_output": c.HdrOutput = b; break;
                        case "strict_tiled_alias": c.StrictTiledAlias = b; break;
                        case "dualsense": c.DualSense = b; break;
                        case "trainer": c.Trainer = b; break;
                        case "hide_welcome_guide": c.HideWelcomeGuide = b; break;
                        case "gtx_mode": c.GtxMode = b; hasGtxMode = true; break;
                        case "gtx_card": if (!string.IsNullOrEmpty(v)) c.GtxCard = v; break;
                        case "gtx_vram": if (v == "4 GB" || v == "6 GB" || v == "8 GB+") c.GtxVram = v; break;
                        case "preset_id": c.PresetId = v; break;
                        case "rain_fix": c.RainFix = b; break;
                        case "low_latency_fg": c.LowLatencyFg = b; break;
                        case "sm86_enabled": c.Sm86Enabled = b; break;
                        case "include_prereleases": c.IncludePrereleases = b; break;
                        case "auto_save_backup": c.AutoSaveBackup = b; break;
                        case "disabled_mods": c.DisabledMods = v; break;
                        case "last_update_backup_dir": c.LastUpdateBackupDir = v; break;
                        case "config_version": c.ConfigVersion = v; break;
                    }
                }
                if (!hasVramMode)
                {
                    c.VramMode = c.Optimize4GbVram ? "4 GB" : (c.Optimize6GbVram ? "6 GB" : (gpu.IsLowVram ? "Auto" : "Off"));
                }
                if (!hasGtxMode && (c.GpuMode.StartsWith("No-RT", StringComparison.OrdinalIgnoreCase) || c.GpuMode.StartsWith("Legacy", StringComparison.OrdinalIgnoreCase)))
                    c.GpuMode = "Auto";
            }
            catch { }
            return c;
        }

        public void Save(string path)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("; Daru Launcher Config");
            sb.AppendLine("[launcher]");
            sb.AppendLine("theme = " + Theme);
            sb.AppendLine("gpu_mode = " + GpuMode);
            sb.AppendLine("console = " + Console);
            sb.AppendLine("fps_cap = " + FpsCap);
            sb.AppendLine("resolution = " + Resolution);
            sb.AppendLine("preload_threads = " + PreloadThreads.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("custom_resolutions = " + CustomResolutions);
            sb.AppendLine("display_mode = " + DisplayMode);
            sb.AppendLine("upscaler = " + Upscaler);
            sb.AppendLine("upscaler_scale = " + UpscalerScale);
            sb.AppendLine("dlss_preset = " + DlssPreset);
            sb.AppendLine("frame_gen = " + FrameGen);
            sb.AppendLine("frame_generator = " + FrameGenerator);
            sb.AppendLine("reflex = " + Reflex);
            sb.AppendLine("reflex2 = " + (Reflex2 ? "1" : "0"));
            sb.AppendLine("dlss_rr = " + (DlssRr ? "1" : "0"));
            sb.AppendLine("dlss_rr_preset = " + DlssRrPreset);
            sb.AppendLine("sharpening = " + Sharpening);
            sb.AppendLine("prompts = " + Prompts);
            sb.AppendLine("controls_mode = " + ControlsMode);
            sb.AppendLine("mouse_camera = " + MouseCamera);
            sb.AppendLine("map_mouse = " + MapMouse);
            sb.AppendLine("force_af = " + ForceAf);
            sb.AppendLine("stream_budget = " + StreamBudget);
            sb.AppendLine("after_launch = " + AfterLaunch);
            sb.AppendLine("skip_intro = " + (SkipIntro ? "1" : "0"));
            sb.AppendLine("ray_tracing = " + (RayTracing ? "1" : "0"));
            sb.AppendLine("vram_mode = " + VramMode);
            sb.AppendLine("optimize_4gb_vram = " + (Optimize4GbVram ? "1" : "0"));
            sb.AppendLine("optimize_6gb_vram = " + (Optimize6GbVram ? "1" : "0"));
            sb.AppendLine("force_60hz = " + (Force60Hz ? "1" : "0"));
            sb.AppendLine("no_tearing = " + (NoTearing ? "1" : "0"));
            sb.AppendLine("hdr_output = " + (HdrOutput ? "1" : "0"));
            sb.AppendLine("strict_tiled_alias = " + (StrictTiledAlias ? "1" : "0"));
            sb.AppendLine("dualsense = " + (DualSense ? "1" : "0"));
            sb.AppendLine("trainer = " + (Trainer ? "1" : "0"));
            sb.AppendLine("hide_welcome_guide = " + (HideWelcomeGuide ? "1" : "0"));
            sb.AppendLine("gtx_mode = " + (GtxMode ? "1" : "0"));
            sb.AppendLine("gtx_card = " + GtxCard);
            sb.AppendLine("gtx_vram = " + GtxVram);
            sb.AppendLine("preset_id = " + PresetId);
            sb.AppendLine("rain_fix = " + (RainFix ? "1" : "0"));
            sb.AppendLine("low_latency_fg = " + (LowLatencyFg ? "1" : "0"));
            sb.AppendLine("sm86_enabled = " + (Sm86Enabled ? "1" : "0"));
            sb.AppendLine("include_prereleases = " + (IncludePrereleases ? "1" : "0"));
            sb.AppendLine("auto_save_backup = " + (AutoSaveBackup ? "1" : "0"));
            sb.AppendLine("disabled_mods = " + DisabledMods);
            sb.AppendLine("last_update_backup_dir = " + LastUpdateBackupDir);
            sb.AppendLine("config_version = " + ConfigVersion);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
        }

        private static string NormalizeGpuModeConfig(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Auto";
            if (raw.StartsWith("Standard", StringComparison.OrdinalIgnoreCase)) return "Standard (RTX / RX 6000+)";
            if (raw.StartsWith("No-RT", StringComparison.OrdinalIgnoreCase) || raw.Equals("nort", StringComparison.OrdinalIgnoreCase)) return "No-RT (GTX 16xx)";
            if (raw.StartsWith("Legacy", StringComparison.OrdinalIgnoreCase)) return "Legacy (GTX 10xx)";
            return "Auto";
        }
    }

    // ========================================================================
    // Auto-Save settings.ini Helper
    // ========================================================================
    static class GameSettingsIni
    {
        public static string GetPath(string larpRoot) { return Path.Combine(larpRoot, @"data\7952987A\settings.ini"); }

        public static Dictionary<string, string> Load(string iniPath)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(iniPath)) return map;
            try
            {
                foreach (string raw in File.ReadAllLines(iniPath, Encoding.UTF8))
                {
                    string t = raw.Trim();
                    if (t.Length == 0 || t.StartsWith(";") || t.StartsWith("#") || t.StartsWith("[")) continue;
                    int eq = t.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = t.Substring(0, eq).Trim();
                    string v = t.Substring(eq + 1);
                    int cmt = v.IndexOfAny(new[] { ';', '#' });
                    if (cmt >= 0) v = v.Substring(0, cmt);
                    v = v.Trim();
                    string renamed;
                    if (SettingsCatalog.RenamedKeys.TryGetValue(k, out renamed)) k = renamed;
                    if (k.Length > 0 && v.Length > 0) map[k] = v;
                }
            }
            catch { }
            return map;
        }

        public static void SetSingleKey(string iniPath, string key, string value)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { key, value } };
            Save(iniPath, dict);
        }

        public static void Save(string iniPath, Dictionary<string, string> updates)
        {
            string dir = Path.GetDirectoryName(iniPath);
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string bakPath = iniPath + ".launcher.bak";
            if (File.Exists(iniPath) && !File.Exists(bakPath))
                File.Copy(iniPath, bakPath, false);

            HashSet<string> picSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "language", "resolution", "frame_rate", "upscaler", "upscaler_mode", "upscaler_sharpening",
                "hud_placement", "hud_scale", "exposure", "frame_generation", "frame_generator", "reflex",
                "texture_detail", "nvapi_cvv", "first_person", "scaling_mode", "taa", "motion_blur",
                "motion_blur_limit", "motion_blur_scale", "gamma", "sync_interval",
                "crowd_density", "traffic_density", "depth_of_field", "vignette", "film_grain",
                "chromatic_aberration", "lens_flares", "color_filter", "color_filter_strength",
                "filter_vibrance", "filter_contrast", "filter_sharpen", "ray_reconstruction", "rr_preset"
            };

            Dictionary<string, string> merged = Load(iniPath);
            foreach (var kv in updates)
            {
                if (string.IsNullOrEmpty(kv.Value) || kv.Value.Equals("default", StringComparison.OrdinalIgnoreCase))
                    merged.Remove(kv.Key);
                else
                    merged[kv.Key] = kv.Value;
            }

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("; Managed by Daru Launcher");
            sb.AppendLine("[picture]");
            foreach (var kv in merged.Where(p => picSet.Contains(p.Key))) sb.AppendLine(kv.Key + " = " + kv.Value);
            sb.AppendLine();
            sb.AppendLine("[untested]");
            foreach (var kv in merged.Where(p => !picSet.Contains(p.Key))) sb.AppendLine(kv.Key + " = " + kv.Value);
            File.WriteAllText(iniPath, sb.ToString(), new UTF8Encoding(false));
        }
    }

    // ========================================================================
    // Custom Vector Graphics & Premium Controls
    // ========================================================================
    static class Gfx
    {
        public static GraphicsPath RoundPath(RectangleF r, float rad)
        {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Max(1f, Math.Min(rad * 2f, Math.Min(r.Width, r.Height)));
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, Brush b, RectangleF r, float rad)
        {
            using (GraphicsPath p = RoundPath(r, rad)) g.FillPath(b, p);
        }

        public static void DrawRound(Graphics g, Pen pen, RectangleF r, float rad)
        {
            using (GraphicsPath p = RoundPath(r, rad)) g.DrawPath(pen, p);
        }

        private static Image _cachedAmerLogo;
        private static bool _amerLogoLoaded;

        private static Image GetAmerLogo()
        {
            if (!_amerLogoLoaded)
            {
                _amerLogoLoaded = true;
                try
                {
                    using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("daru_logo.png"))
                    {
                        if (s != null)
                        {
                            using (Image img = Image.FromStream(s))
                            {
                                _cachedAmerLogo = new Bitmap(img);
                            }
                        }
                    }
                }
                catch { }
            }
            return _cachedAmerLogo;
        }

        // Premium sculpted ruby wine glass emblem on brushed obsidian squircle (or embedded PNG logo)
        public static void DrawAmerEmblem(Graphics g, Rectangle bounds, Palette pal, float cornerRadius)
        {
            Image logo = GetAmerLogo();
            if (logo != null)
            {
                g.SmoothingMode = SmoothingMode.HighQuality;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.DrawImage(logo, bounds);
                return;
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float x = bounds.X, y = bounds.Y, w = bounds.Width, h = bounds.Height, s = Math.Min(w, h);
            float cx = x + w * 0.50f;

            using (GraphicsPath clip = RoundPath(bounds, cornerRadius))
            {
                g.SetClip(clip);

                // 1. Brushed carbon-obsidian backdrop + deep ruby studio backlight glow
                using (LinearGradientBrush bg = new LinearGradientBrush(
                    new PointF(x, y), new PointF(x, y + h),
                    Color.FromArgb(32, 26, 31), Color.FromArgb(11, 10, 12)))
                {
                    g.FillRectangle(bg, x, y, w, h);
                }
                using (GraphicsPath glowPath = new GraphicsPath())
                {
                    glowPath.AddEllipse(x - s * 0.08f, y - s * 0.08f, s * 1.16f, s * 1.08f);
                    using (PathGradientBrush pgb = new PathGradientBrush(glowPath))
                    {
                        pgb.CenterPoint = new PointF(cx, y + s * 0.44f);
                        pgb.CenterColor = Color.FromArgb(82, 212, 28, 60);
                        pgb.SurroundColors = new[] { Color.FromArgb(0, 11, 10, 12) };
                        g.FillPath(pgb, glowPath);
                    }
                }

                // Subtle metallic ruby inner squircle ring
                float inset = s * 0.085f;
                RectangleF innerRect = new RectangleF(x + inset, y + inset, w - inset * 2f, h - inset * 2f);
                using (Pen innerRing = new Pen(Color.FromArgb(48, 224, 72, 102), Math.Max(0.8f, s * 0.014f)))
                {
                    DrawRound(g, innerRing, innerRect, Math.Max(2f, cornerRadius * 0.72f));
                }

                // 2. Soft floor reflection shadow under wine glass pedestal
                using (SolidBrush floorSh = new SolidBrush(Color.FromArgb(115, 0, 0, 0)))
                    g.FillEllipse(floorSh, cx - s * 0.19f, y + s * 0.805f, s * 0.38f, s * 0.065f);

                // 3. Crystal pedestal base & slender stem
                using (LinearGradientBrush baseGrad = new LinearGradientBrush(
                    new PointF(cx - s * 0.16f, y + s * 0.78f), new PointF(cx + s * 0.16f, y + s * 0.84f),
                    Color.FromArgb(220, 216, 222), Color.FromArgb(132, 122, 134)))
                {
                    g.FillEllipse(baseGrad, cx - s * 0.165f, y + s * 0.785f, s * 0.33f, s * 0.056f);
                }
                using (Pen baseRim = new Pen(Color.FromArgb(150, 255, 245, 248), Math.Max(0.9f, s * 0.014f)))
                    g.DrawArc(baseRim, cx - s * 0.165f, y + s * 0.785f, s * 0.33f, s * 0.056f, 190, 160);

                float stemW = Math.Max(1.8f, s * 0.044f);
                using (LinearGradientBrush stemGrad = new LinearGradientBrush(
                    new PointF(cx - stemW, y + s * 0.56f), new PointF(cx + stemW, y + s * 0.81f),
                    Color.FromArgb(242, 236, 240), Color.FromArgb(138, 126, 136)))
                {
                    g.FillRectangle(stemGrad, cx - stemW * 0.5f, y + s * 0.575f, stemW, s * 0.232f);
                }

                // 4. Sculpted Bordeaux tulip glass bowl
                using (GraphicsPath bowl = new GraphicsPath())
                {
                    float rimY = y + s * 0.185f;
                    float rimHalf = s * 0.175f;
                    float botY = y + s * 0.595f;
                    bowl.AddLine(cx - rimHalf, rimY, cx + rimHalf, rimY);
                    bowl.AddBezier(
                        cx + rimHalf, rimY,
                        cx + s * 0.245f, y + s * 0.375f,
                        cx + s * 0.210f, y + s * 0.560f,
                        cx, botY);
                    bowl.AddBezier(
                        cx, botY,
                        cx - s * 0.210f, y + s * 0.560f,
                        cx - s * 0.245f, y + s * 0.375f,
                        cx - rimHalf, rimY);
                    bowl.CloseFigure();

                    // Translucent crystal body fill
                    using (LinearGradientBrush crystalBg = new LinearGradientBrush(
                        new PointF(cx - s * 0.22f, rimY), new PointF(cx + s * 0.22f, botY),
                        Color.FromArgb(36, 255, 250, 252), Color.FromArgb(14, 190, 175, 185)))
                    {
                        g.FillPath(crystalBg, bowl);
                    }

                    // 5. Rich ruby-garnet red wine liquid clipped inside bowl
                    GraphicsState bowlClip = g.Save();
                    g.SetClip(bowl, CombineMode.Intersect);
                    float liqY = y + s * 0.375f;
                    using (LinearGradientBrush wineGrad = new LinearGradientBrush(
                        new PointF(cx, liqY), new PointF(cx, botY + s * 0.02f),
                        Color.FromArgb(240, 48, 82), Color.FromArgb(88, 6, 22)))
                    {
                        ColorBlend cb = new ColorBlend(3);
                        cb.Positions = new[] { 0.0f, 0.45f, 1.0f };
                        cb.Colors = new[]
                        {
                            Color.FromArgb(236, 44, 78),
                            Color.FromArgb(182, 18, 46),
                            Color.FromArgb(84, 6, 22)
                        };
                        wineGrad.InterpolationColors = cb;
                        g.FillRectangle(wineGrad, cx - s * 0.28f, liqY, s * 0.56f, botY - liqY + s * 0.04f);
                    }

                    // Ruby liquid top meniscus surface (glistening oval)
                    RectangleF menRect = new RectangleF(cx - s * 0.205f, liqY - s * 0.030f, s * 0.410f, s * 0.062f);
                    using (LinearGradientBrush menGrad = new LinearGradientBrush(
                        new PointF(menRect.Left, menRect.Top), new PointF(menRect.Right, menRect.Bottom),
                        Color.FromArgb(255, 118, 142), Color.FromArgb(172, 18, 46)))
                    {
                        g.FillEllipse(menGrad, menRect);
                    }
                    using (Pen menRim = new Pen(Color.FromArgb(165, 255, 198, 208), Math.Max(0.8f, s * 0.012f)))
                        g.DrawArc(menRim, menRect, 15, 150);

                    // Luminous ruby core glow inside lower bowl
                    using (GraphicsPath coreGlow = new GraphicsPath())
                    {
                        coreGlow.AddEllipse(cx - s * 0.13f, y + s * 0.43f, s * 0.22f, s * 0.14f);
                        using (PathGradientBrush cgb = new PathGradientBrush(coreGlow))
                        {
                            cgb.CenterPoint = new PointF(cx - s * 0.03f, y + s * 0.49f);
                            cgb.CenterColor = Color.FromArgb(110, 255, 92, 120);
                            cgb.SurroundColors = new[] { Color.FromArgb(0, 180, 16, 44) };
                            g.FillPath(cgb, coreGlow);
                        }
                    }

                    // Left crystal specular reflection curve
                    using (Pen glintPen = new Pen(Color.FromArgb(155, 255, 248, 250), Math.Max(1.3f, s * 0.026f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    {
                        g.DrawBezier(glintPen,
                            cx - s * 0.140f, y + s * 0.240f,
                            cx - s * 0.185f, y + s * 0.355f,
                            cx - s * 0.172f, y + s * 0.465f,
                            cx - s * 0.105f, y + s * 0.535f);
                    }
                    g.Restore(bowlClip);

                    // Crisp crystal bowl outline + subtle top rim ellipse
                    using (Pen bowlPen = new Pen(Color.FromArgb(185, 242, 232, 238), Math.Max(1.0f, s * 0.020f)))
                        g.DrawPath(bowlPen, bowl);
                    using (Pen rimHi = new Pen(Color.FromArgb(200, 255, 246, 250), Math.Max(0.9f, s * 0.015f)))
                        g.DrawEllipse(rimHi, cx - rimHalf, rimY - s * 0.022f, rimHalf * 2f, s * 0.044f);
                }

                g.ResetClip();
            }

            using (Pen border = new Pen(pal.IsDark ? Color.FromArgb(128, 48, 66) : pal.BorderStrong, 1.2f))
                DrawRound(g, border, bounds, cornerRadius);
        }
    }

    class ThemedMenuRenderer : ToolStripProfessionalRenderer
    {
        private readonly Palette _pal;
        public ThemedMenuRenderer(Palette pal) { _pal = pal; }
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (SolidBrush b = new SolidBrush(_pal.BgElevated)) e.Graphics.FillRectangle(b, e.AffectedBounds);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (Pen p = new Pen(_pal.BorderStrong, 1f)) e.Graphics.DrawRectangle(p, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            Rectangle r = new Rectangle(3, 1, e.Item.Width - 6, e.Item.Height - 2);
            if (e.Item.Selected) { using (SolidBrush b = new SolidBrush(_pal.Accent)) Gfx.FillRound(e.Graphics, b, r, 4); }
            else { using (SolidBrush b = new SolidBrush(_pal.BgElevated)) e.Graphics.FillRectangle(b, e.Item.ContentRectangle); }
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Selected ? _pal.AccentFg : _pal.Fg;
            base.OnRenderItemText(e);
        }
    }

    class NavButton : Control
    {
        public bool Active { get; set; }
        public string Glyph { get; set; }
        public int BadgeCount { get; set; }
        public Palette Pal { get; set; }
        public float Dpi { get; set; }
        private bool _hover;

        public NavButton(string glyph, string text, float dpi, int widthPx = 104)
        {
            Glyph = glyph; Text = text; Dpi = dpi;
            Size = new Size((int)Math.Round(widthPx * dpi), (int)Math.Round(38 * dpi));
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Pal == null) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Pal.BgElevated);

            RectangleF pill = new RectangleF(4f * Dpi, 1f, Width - 8f * Dpi, Height - 2f);
            if (Active)
            {
                using (SolidBrush b = new SolidBrush(Pal.Surface)) Gfx.FillRound(g, b, pill, 6 * Dpi);
                using (LinearGradientBrush acc = new LinearGradientBrush(
                    new PointF(0, 6 * Dpi), new PointF(0, Height - 6 * Dpi),
                    Pal.Accent, Pal.AccentLight))
                    Gfx.FillRound(g, acc, new RectangleF(0f, 6 * Dpi, Math.Max(3f, 3.5f * Dpi), Height - 12 * Dpi), 1.8f * Dpi);
            }
            else if (_hover)
            {
                using (SolidBrush b = new SolidBrush(Pal.SurfaceHover)) Gfx.FillRound(g, b, pill, 6 * Dpi);
            }

            Color tc = Active ? Pal.Fg : (_hover ? Pal.Fg : Pal.FgMuted);
            Color gc = Active ? Pal.Accent : (_hover ? Pal.Fg : Pal.FgSubtle);
            DrawVectorIcon(g, gc);

            float leftX = 33f * Dpi;
            float rightPad = BadgeCount > 0 ? (28f * Dpi) : (8f * Dpi);
            StringFormat sf = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            using (Font tf = new Font("Segoe UI", 9.1f, Active ? FontStyle.Bold : FontStyle.Regular))
            using (SolidBrush tb = new SolidBrush(tc))
                g.DrawString(Text, tf, tb, new RectangleF(leftX, 0, Math.Max(20f, Width - leftX - rightPad), Height), sf);

            if (BadgeCount > 0)
            {
                string bTxt = BadgeCount > 9 ? "9+" : BadgeCount.ToString(CultureInfo.InvariantCulture);
                float bw = 17f * Dpi, bh = 16f * Dpi;
                RectangleF br = new RectangleF(Width - bw - 7f * Dpi, (Height - bh) * 0.5f, bw, bh);
                using (SolidBrush bb = new SolidBrush(Pal.Warn)) Gfx.FillRound(g, bb, br, bh * 0.5f);
                using (Font bf = new Font("Segoe UI", 7.3f, FontStyle.Bold))
                using (SolidBrush btb = new SolidBrush(Color.FromArgb(16, 14, 16)))
                    g.DrawString(bTxt, bf, btb, br, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
            }
        }

        private void DrawVectorIcon(Graphics g, Color c)
        {
            float cx = 19f * Dpi, cy = Height * 0.5f, s = 5.0f * Dpi;
            using (Pen p = new Pen(c, Math.Max(1.4f, 1.45f * Dpi)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (SolidBrush b = new SolidBrush(c))
            {
                if (Glyph == "play")
                {
                    PointF[] tri = new[] { new PointF(cx - s * 0.6f, cy - s * 0.85f), new PointF(cx + s * 0.9f, cy), new PointF(cx - s * 0.6f, cy + s * 0.85f) };
                    g.FillPolygon(b, tri);
                }
                else if (Glyph == "setup")
                {
                    PointF[] sh = new[] {
                        new PointF(cx, cy - s * 1.05f),
                        new PointF(cx + s * 0.88f, cy - s * 0.65f),
                        new PointF(cx + s * 0.76f, cy + s * 0.3f),
                        new PointF(cx, cy + s * 1.05f),
                        new PointF(cx - s * 0.76f, cy + s * 0.3f),
                        new PointF(cx - s * 0.88f, cy - s * 0.65f)
                    };
                    g.DrawPolygon(p, sh);
                    g.DrawLines(p, new[] { new PointF(cx - s * 0.36f, cy + s * 0.02f), new PointF(cx - s * 0.08f, cy + s * 0.34f), new PointF(cx + s * 0.42f, cy - s * 0.30f) });
                }
                else if (Glyph == "settings")
                {
                    g.DrawLine(p, cx - s, cy - s * 0.42f, cx + s, cy - s * 0.42f);
                    g.DrawLine(p, cx - s, cy + s * 0.42f, cx + s, cy + s * 0.42f);
                    float r = 2.0f * Dpi;
                    g.FillEllipse(b, cx - s * 0.45f - r, cy - s * 0.42f - r, r * 2, r * 2);
                    g.FillEllipse(b, cx + s * 0.38f - r, cy + s * 0.42f - r, r * 2, r * 2);
                }
                else if (Glyph == "mods")
                {
                    g.DrawRectangle(p, cx - s, cy - s * 0.72f, s * 0.85f, s * 0.85f);
                    g.DrawRectangle(p, cx + s * 0.15f, cy - s * 0.72f, s * 0.85f, s * 0.85f);
                    g.DrawRectangle(p, cx - s, cy + s * 0.18f, s * 0.85f, s * 0.85f);
                    g.FillRectangle(b, cx + s * 0.15f, cy + s * 0.18f, s * 0.85f, s * 0.85f);
                }
                else if (Glyph == "gtx")
                {
                    // Compact GPU card outline with dual fan rings.
                    g.DrawRectangle(p, cx - s, cy - s * 0.65f, s * 2f, s * 1.3f);
                    float r = 2.1f * Dpi;
                    g.DrawEllipse(p, cx - s * 0.45f - r, cy - r, r * 2f, r * 2f);
                    g.DrawEllipse(p, cx + s * 0.45f - r, cy - r, r * 2f, r * 2f);
                }
                else if (Glyph == "radio")
                {
                    // Compact music note icon.
                    float r = 2.1f * Dpi;
                    g.FillEllipse(b, cx - s * 0.72f, cy + s * 0.12f, r * 1.9f, r * 1.45f);
                    g.FillEllipse(b, cx + s * 0.18f, cy - s * 0.06f, r * 1.9f, r * 1.45f);
                    g.DrawLine(p, cx - s * 0.72f + r * 1.75f, cy + s * 0.25f, cx - s * 0.72f + r * 1.75f, cy - s * 0.72f);
                    g.DrawLine(p, cx + s * 0.18f + r * 1.75f, cy + s * 0.08f, cx + s * 0.18f + r * 1.75f, cy - s * 0.90f);
                    g.DrawLine(p, cx - s * 0.72f + r * 1.75f, cy - s * 0.72f, cx + s * 0.18f + r * 1.75f, cy - s * 0.90f);
                }
                else
                {
                    g.DrawRectangle(p, cx - s, cy - s * 0.78f, s * 2f, s * 1.56f);
                    g.DrawLines(p, new[] { new PointF(cx - s * 0.52f, cy - s * 0.28f), new PointF(cx - s * 0.14f, cy), new PointF(cx - s * 0.52f, cy + s * 0.28f) });
                    g.DrawLine(p, cx + s * 0.05f, cy + s * 0.28f, cx + s * 0.52f, cy + s * 0.28f);
                }
            }
        }
    }

    class AccentButton : Control
    {
        public bool Primary { get; set; }
        public bool DangerStyle { get; set; }
        public Palette Pal { get; set; }
        private bool _hover, _down;

        public AccentButton(string text, bool primary = false)
        {
            Text = text; Primary = primary; Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Pal == null) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Pal.Bg);

            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fill, fg, border;
            if (!Enabled) { fill = Pal.Surface; fg = Pal.FgSubtle; border = Pal.Border; }
            else if (Primary)
            {
                fill = _down ? Pal.AccentDark : (_hover ? Pal.AccentHover : Pal.Accent);
                fg = Pal.AccentFg;
                border = _hover ? Pal.AccentLight : Pal.Accent;
            }
            else if (DangerStyle) { fill = _hover ? Color.FromArgb(185, 28, 28) : Color.FromArgb(148, 24, 24); fg = Color.White; border = fill; }
            else { fill = _hover ? Pal.SurfaceHover : Pal.Surface; fg = Pal.Fg; border = _hover ? Pal.BorderStrong : Pal.Border; }

            using (SolidBrush b = new SolidBrush(fill)) Gfx.FillRound(g, b, r, 6);
            using (Pen pen = new Pen(border, 1f)) Gfx.DrawRound(g, pen, r, 6);
            using (Font f = new Font("Segoe UI", Primary ? 9.6f : 8.8f, Primary ? FontStyle.Bold : FontStyle.Regular))
            using (SolidBrush tb = new SolidBrush(fg))
                g.DrawString(Text, f, tb, r, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
        }
    }

    class ToggleSwitch : Control
    {
        private bool _checked, _hover;
        public Palette Pal { get; set; }
        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set { if (_checked != value) { _checked = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); } }
        }
        public ToggleSwitch(float dpi)
        {
            Size = new Size((int)Math.Round(46 * dpi), (int)Math.Round(24 * dpi));
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Pal == null) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Pal.BgElevated);
            RectangleF track = new RectangleF(1, 1, Width - 3, Height - 3);
            float rad = track.Height / 2f;
            Color bg = _checked ? (_hover ? Pal.AccentHover : Pal.Accent) : (_hover ? Pal.SurfaceHover : Pal.Surface);
            Color bd = _checked ? bg : (_hover ? Pal.BorderStrong : Pal.Border);
            using (SolidBrush b = new SolidBrush(bg)) Gfx.FillRound(g, b, track, rad);
            using (Pen p = new Pen(bd, 1f)) Gfx.DrawRound(g, p, track, rad);
            float pad = 3.5f, thumbD = track.Height - pad * 2f;
            float tx = _checked ? (track.Right - thumbD - pad) : (track.Left + pad);
            using (SolidBrush tb = new SolidBrush(_checked ? Pal.AccentFg : Pal.FgMuted))
                g.FillEllipse(tb, tx, track.Top + pad, thumbD, thumbD);
        }
    }

    class SegmentedControl : Control
    {
        public string[] Items { get; private set; }
        public Palette Pal { get; set; }
        private int _selected = 0, _hoverIdx = -1;
        public event EventHandler SelectedChanged;

        public string SelectedValue
        {
            get { return (Items != null && _selected >= 0 && _selected < Items.Length) ? Items[_selected] : ""; }
            set
            {
                if (Items == null) return;
                for (int i = 0; i < Items.Length; i++)
                {
                    if (string.Equals(Items[i], value, StringComparison.OrdinalIgnoreCase))
                    {
                        if (_selected != i) { _selected = i; Invalidate(); }
                        return;
                    }
                }
            }
        }

        public SegmentedControl(string[] items, float dpi)
        {
            Items = items; Cursor = Cursors.Hand;
            Height = (int)Math.Round(30 * dpi);
            int totalW = 0;
            foreach (string it in items) totalW += Math.Max(46, it.Length * 8 + 20);
            Width = (int)Math.Round(Math.Min(355, Math.Max(136, totalW)) * dpi);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        private int HitIndex(int mx)
        {
            if (Items == null || Items.Length == 0) return -1;
            return Math.Max(0, Math.Min(Items.Length - 1, (int)((mx - 2f) / ((Width - 4f) / Items.Length))));
        }
        protected override void OnMouseMove(MouseEventArgs e) { int h = HitIndex(e.X); if (h != _hoverIdx) { _hoverIdx = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { _hoverIdx = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            int idx = HitIndex(e.X);
            if (idx >= 0 && idx != _selected) { _selected = idx; Invalidate(); if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty); }
            base.OnMouseClick(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Pal == null || Items == null || Items.Length == 0) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Pal.BgElevated);
            RectangleF outer = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (SolidBrush bg = new SolidBrush(Pal.Surface)) Gfx.FillRound(g, bg, outer, 6);
            using (Pen bd = new Pen(Pal.Border, 1f)) Gfx.DrawRound(g, bd, outer, 6);
            float segW = (Width - 6f) / Items.Length;
            StringFormat sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
            for (int i = 0; i < Items.Length; i++)
            {
                RectangleF sr = new RectangleF(3f + i * segW, 3f, segW, Height - 6f);
                bool active = (i == _selected);
                if (active) { using (SolidBrush ab = new SolidBrush(Pal.Accent)) Gfx.FillRound(g, ab, sr, 4.5f); }
                else if (i == _hoverIdx) { using (SolidBrush hb = new SolidBrush(Pal.SurfaceHover)) Gfx.FillRound(g, hb, sr, 4.5f); }
                Color fg = active ? Pal.AccentFg : (i == _hoverIdx ? Pal.Fg : Pal.FgMuted);
                using (Font f = new Font("Segoe UI", 8.2f, active ? FontStyle.Bold : FontStyle.Regular))
                using (SolidBrush tb = new SolidBrush(fg)) g.DrawString(Items[i], f, tb, sr, sf);
            }
        }
    }

    class ModernDropdown : Control
    {
        public List<string> Items { get; private set; }
        public bool AllowCustom { get; set; }
        public Palette Pal { get; set; }
        private string _value = "";
        private bool _hover;
        public event EventHandler SelectedChanged;

        public string SelectedValue
        {
            get { return _value; }
            set { if (_value != value) { _value = value ?? ""; Invalidate(); } }
        }
        public ModernDropdown(IEnumerable<string> items, float dpi, int logicalW = 175, bool allowCustom = false)
        {
            Items = new List<string>(items); AllowCustom = allowCustom;
            _value = Items.Count > 0 ? Items[0] : "";
            Size = new Size((int)Math.Round(logicalW * dpi), (int)Math.Round(30 * dpi));
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (Pal == null) return;
            ContextMenuStrip cms = new ContextMenuStrip { Renderer = new ThemedMenuRenderer(Pal), ShowImageMargin = false, Font = new Font("Segoe UI", 8.8f), MaximumSize = new Size(Math.Max(Width, 210), 340) };
            foreach (string opt in Items)
            {
                string captured = opt;
                bool isSel = string.Equals(opt, _value, StringComparison.OrdinalIgnoreCase);
                ToolStripMenuItem mi = new ToolStripMenuItem(isSel ? ("\u25CF  " + opt) : ("    " + opt));
                mi.Click += (s, ev) => { if (_value != captured) { _value = captured; Invalidate(); if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty); } };
                cms.Items.Add(mi);
            }
            if (AllowCustom)
            {
                cms.Items.Add(new ToolStripSeparator());
                ToolStripMenuItem ci = new ToolStripMenuItem("    Custom...");
                ci.Click += (s, ev) =>
                {
                    string entered = PromptCustom(FindForm(), _value, Pal);
                    if (entered != null && entered.Trim().Length > 0) { _value = entered.Trim(); Invalidate(); if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty); }
                };
                cms.Items.Add(ci);
            }
            cms.Show(this, new Point(0, Height + 2));
        }

        internal static string PromptCustom(Form owner, string current, Palette pal)
        {
            using (Form dlg = new Form { Text = "Custom Value", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MaximizeBox = false, MinimizeBox = false, ClientSize = new Size(300, 114), BackColor = pal.BgElevated, ForeColor = pal.Fg, Font = new Font("Segoe UI", 9.2f) })
            {
                dlg.HandleCreated += (s, e) => NativeApi.SetTitleBarTheme(dlg.Handle, pal.IsDark);
                TextBox tb = new TextBox { Text = current, Location = new Point(16, 16), Size = new Size(268, 28), BackColor = pal.Surface, ForeColor = pal.Fg, BorderStyle = BorderStyle.FixedSingle };
                Button ok = new Button { Text = "Apply", DialogResult = DialogResult.OK, Location = new Point(124, 62), Size = new Size(76, 32), FlatStyle = FlatStyle.Flat, BackColor = pal.Accent, ForeColor = pal.AccentFg };
                ok.FlatAppearance.BorderSize = 0;
                Button cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(208, 62), Size = new Size(76, 32), FlatStyle = FlatStyle.Flat, BackColor = pal.Surface, ForeColor = pal.Fg };
                cancel.FlatAppearance.BorderColor = pal.Border;
                dlg.Controls.AddRange(new Control[] { tb, ok, cancel });
                dlg.AcceptButton = ok; dlg.CancelButton = cancel;
                return dlg.ShowDialog(owner) == DialogResult.OK ? tb.Text : null;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Pal == null) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Parent != null ? Parent.BackColor : Pal.BgElevated);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (SolidBrush b = new SolidBrush(_hover ? Pal.SurfaceHover : Pal.Surface)) Gfx.FillRound(g, b, r, 6);
            using (Pen p = new Pen(_hover ? Pal.BorderStrong : Pal.Border, 1f)) Gfx.DrawRound(g, p, r, 6);
            using (Font f = new Font("Segoe UI", 8.8f))
            using (SolidBrush tb = new SolidBrush(Pal.Fg))
                g.DrawString(_value, f, tb, new RectangleF(10, 0, Width - 30, Height), new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter });
            float cx = Width - 14f, cy = Height / 2f;
            using (Pen cp = new Pen(_hover ? Pal.Accent : Pal.FgMuted, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            { g.DrawLine(cp, cx - 4f, cy - 2f, cx, cy + 2.5f); g.DrawLine(cp, cx, cy + 2.5f, cx + 4f, cy - 2f); }
        }
    }

    class CardPanel : Panel
    {
        public Palette Pal { get; set; }
        public bool TopAccentBar { get; set; }
        public CardPanel() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true); }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Pal == null) { base.OnPaint(e); return; }
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Pal.Bg);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath clip = Gfx.RoundPath(r, 8))
            {
                using (SolidBrush b = new SolidBrush(Pal.BgElevated)) g.FillPath(b, clip);
                if (TopAccentBar && Width > 10)
                {
                    g.SetClip(clip);
                    using (SolidBrush bAcc = new SolidBrush(Pal.Accent))
                        g.FillRectangle(bAcc, 0, 0, Width, 2.5f);
                    g.ResetClip();
                }
                using (Pen p = new Pen(Pal.Border, 1f)) g.DrawPath(p, clip);
            }
        }
    }

    class SettingRowPanel : Panel
    {
        public string SettingKey, Category, TitleText, DescText;
        public bool IsModified;
        public Palette Pal;
        public Control RightControl;
        public Func<string> GetValue;
        public Action<string> SetValue;
        private readonly float _dpi;

        public SettingRowPanel(string key, string category, string title, string desc, float dpi, bool compact = false)
        {
            SettingKey = key; Category = category; TitleText = title; DescText = desc; _dpi = dpi;
            Height = (int)Math.Round((compact ? 48 : 54) * dpi);
            Margin = new Padding(0);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Resize += (s, e) => PositionRightControl();
        }
        public void AttachControl(Control ctrl) { RightControl = ctrl; Controls.Add(ctrl); PositionRightControl(); }
        public void PositionRightControl()
        {
            if (RightControl == null) return;
            RightControl.Left = Math.Max((int)Math.Round(210 * _dpi), Width - RightControl.Width - (int)Math.Round(16 * _dpi));
            RightControl.Top = (Height - RightControl.Height) / 2;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            if (Pal == null) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Pal.BgElevated);
            int padL = (int)Math.Round(16 * _dpi);
            int rightLimit = RightControl != null ? (RightControl.Left - (int)Math.Round(14 * _dpi)) : (Width - padL);
            int textW = Math.Max(100, rightLimit - padL);
            int titleX = padL;
            bool hasDesc = !string.IsNullOrEmpty(DescText);
            float titleY = hasDesc ? (7f * _dpi) : ((Height - 20f * _dpi) / 2f);
            if (IsModified)
            {
                float d = 7f * _dpi;
                using (SolidBrush dot = new SolidBrush(Pal.Accent)) g.FillEllipse(dot, padL, titleY + 5f * _dpi, d, d);
                titleX += (int)Math.Round(13 * _dpi);
                textW -= (int)Math.Round(13 * _dpi);
            }
            StringFormat sf = new StringFormat { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            using (Font tf = new Font("Segoe UI", 9.1f, FontStyle.Bold))
            using (SolidBrush tb = new SolidBrush(Pal.Fg))
                g.DrawString(TitleText, tf, tb, new RectangleF(titleX, titleY, textW, 20f * _dpi), sf);
            if (hasDesc)
            {
                using (Font df = new Font("Segoe UI", 8.0f))
                using (SolidBrush db = new SolidBrush(Pal.FgMuted))
                    g.DrawString(DescText, df, db, new RectangleF(padL, 28f * _dpi, Math.Max(100, rightLimit - padL), 18f * _dpi), sf);
            }
            using (Pen div = new Pen(Pal.Border, 1f)) g.DrawLine(div, padL, Height - 1, Width - padL, Height - 1);
        }
    }

    // ========================================================================
    // Main Daru Launcher Form (Clean, Minimal, Gamer-First)
    // ========================================================================
    class LauncherForm : Form
    {
        private const string AppVersion = "1.2.1";
        private readonly string _larpRoot, _configPath;
        private readonly NativeApi.GpuInfo _gpu;
        private readonly Size _nativeRes;
        private readonly int _nativeHz, _logicalCores;
        private readonly float _dpi;

        private LauncherConfig _cfg;
        private Palette _pal;
        private string _gameDir = "";
        private bool _loadingUi = false;
        private bool _advancedBuilt = false;
        private string _advFilter = "All";

        private int S(int px) { return (int)Math.Round(px * _dpi); }
        private Point P(int x, int y) { return new Point(S(x), S(y)); }
        private Size Z(int w, int h) { return new Size(S(w), S(h)); }

        private Process _activeProc;
        private string _activeKind = "";
        // Compile Shaders: the game window is kept hidden, progress comes from the log
        // ("queued=N" once, then "(M being made)" every 5 s), and PLAY can follow it.
        private System.Windows.Forms.Timer _hideTimer;
        private long _preloadTotal;
        private bool _playAfterPreload;
        private string _preloadFlagPath, _activeCacheSubDir, _activeExePath;
        private bool _downloadingRuntimes = false;
        private string _missingAction = "";
        private int? _nvShaderHeapMb = null;
        private bool _pagefilePrompted = false;
        private bool _driverWarned = false;
        private bool _diskSuboptPrompted = false;
        private System.Windows.Forms.Timer _diskWatchTimer;
        private long _lastCheckedFreeDiskGb = -1;
        private bool _switchedTo60 = false;
        private int _origHz = 0;
        private StreamWriter _logWriter;
        private string _activeLogPath, _activeArchivePath;
        private readonly object _logLock = new object();

        // Top Bar & Bottom Status Bar (Daru Obsidian + Amber Left Rail)
        private Panel _topBar, _bottomBar, _contentHost, _brandLogoPanel, _updateBanner;
        private Label _lblBrandMain, _lblVersionCaption, _lblUpdateBanner;
        private AccentButton _btnUpdateBannerAction, _btnRollbackUpdate;
        private NavButton _navPlay, _navMods, _navSetup, _navSettings, _navLogs, _navGtx, _navRadio;
        private AccentButton _btnThemeToggle, _btnCheckUpdate;
        private string _pendingUpdateTag = "", _pendingUpdateZipUrl = "", _pendingUpdateSumsUrl = "", _pendingUpdateZipName = "";
        private bool _updatingApp = false;

        // Pages
        private Panel _pagePlay, _pageMods, _pageSetup, _pageSettings, _pageLogs, _pageGtx, _pageRadio;
        private FlowLayoutPanel _modsListPanel;
        private Label _lblModsSummary, _lblRamChip;
        private SegmentedControl _segPresetTier;
        private ToggleSwitch _chkPrerelease;
        private readonly Dictionary<string, Panel> _presetCards = new Dictionary<string, Panel>(StringComparer.OrdinalIgnoreCase);
        private AccentButton _btnChipRain, _btnChipSm86, _btnChipLowLat, _btnChipBackup, _btnUpgradeApply720;

        // Single source-of-truth preset table (avoids drift between ini writer and UI cards)
        private sealed class DaruPresetSpec
        {
            public readonly string Id, Title, Res, Scale, Sharp, FrameGen, Badge;
            public readonly bool Experimental;
            public DaruPresetSpec(string id, string title, string res, string scale, string sharp, string fg, string badge, bool experimental)
            { Id = id; Title = title; Res = res; Scale = scale; Sharp = sharp; FrameGen = fg; Badge = badge; Experimental = experimental; }
        }
        private static readonly DaruPresetSpec[] DaruPresets = new[]
        {
            new DaruPresetSpec("720p-2x", "720p 2x", "1280x720", "0.667", "off", "2x", "DEFAULT", false),
            new DaruPresetSpec("720p-3x", "720p 3x", "1280x720", "0.667", "off", "3x", "SMOOTH+", false),
            new DaruPresetSpec("936p-2x", "936p 2x", "1664x936", "0.50",  "0.4", "2x", "SHARP", false),
            new DaruPresetSpec("936p-3x", "936p 3x", "1664x936", "0.50",  "0.4", "3x", "6 GB+", true),
        };
        private static DaruPresetSpec FindPreset(string id)
        {
            foreach (var p in DaruPresets) if (string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase)) return p;
            return DaruPresets[0];
        }

        // Play Page
        private CardPanel _cardHero;
        private TableLayoutPanel _bentoGrid;
        private Label _lblHeroStatus, _lblPreloadStat, _lblFactsBar, _lblReadinessPill, _lblFgTileDesc;
        private AccentButton _btnPlay, _btnStop, _btnPreload, _btnFullCompile, _btnMissingFix;
        private AccentButton _btnSm86Main;
        private Label _lblSm86RowDesc;
        private bool _installingSm86 = false;
        private System.Windows.Media.MediaPlayer _radioPlayer;
        private List<string> _radioTracks = new List<string>();
        private List<string> _radioPlaylists = new List<string>();
        private Dictionary<string, string> _radioPlaylistHotkeys = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<int, string> _radioHotkeyIdToPlaylist = new Dictionary<int, string>();
        private string _radioActivePlaylist = "";
        private int _radioIndex = -1;
        private bool _radioPlaying = false;
        private bool _radioShuffle = false;
        private double _radioVolume = 0.7;
        private Random _radioRng = new Random();
        private AccentButton _btnRadioPlay, _btnRadioPrev, _btnRadioNext, _btnRadioShuffle;
        private Label _lblRadioDesc;
        private ListBox _lstRadioPlaylists, _lstRadioTracks;
        private ModernDropdown _ddRadioHotkey;
        private bool _radioUiLoading = false;
        private static readonly string[] RadioExts = { ".mp3", ".wav", ".m4a", ".wma", ".aac", ".flac" };
        private static readonly string[] RadioHotkeyChoices = { "None", "Ctrl+Alt+1", "Ctrl+Alt+2", "Ctrl+Alt+3", "Ctrl+Alt+4", "Ctrl+Alt+5", "Ctrl+Alt+6", "Ctrl+Alt+7", "Ctrl+Alt+8", "Ctrl+Alt+9", "Ctrl+Alt+F7", "Ctrl+Alt+F8", "Ctrl+Alt+F9", "Ctrl+Alt+F10" };
        private ProgressBar _progPreload;

        // Quick Settings on Play (synced live with Settings)
        private ModernDropdown _qRes, _qScale, _qCrowd, _qTraffic;
        private SegmentedControl _qFps, _qConsole, _qUpscaler, _qFg, _qTex;
        private ModernDropdown _qFgBackend;
        private ToggleSwitch _qOpt4Gb, _qOpt6Gb, _qGtxMode, _qRt;
        private ModernDropdown _qGpuMode, _ddGpuMode;
        private Label _lblGpuTileDesc, _lblResRtDesc, _lblRtStatus;
        private Label _lbl6GbStatus;

        // GTX Cards Page (Optional legacy/No-RT page below Logs)
        private ToggleSwitch _tgGtxEnable;
        private SegmentedControl _segGtxVram;
        private Label _lblGtxRuntimeStatus, _lblGtxApplySummary;
        private readonly Dictionary<string, AccentButton> _gtxCardButtons = new Dictionary<string, AccentButton>(StringComparer.OrdinalIgnoreCase);

        private struct GtxCardSpec
        {
            public readonly string Name, DefaultVram, ModeNote;
            public readonly bool RequiresMeshEmu;
            public GtxCardSpec(string name, string defaultVram, bool requiresMeshEmu, string modeNote)
            { Name = name; DefaultVram = defaultVram; RequiresMeshEmu = requiresMeshEmu; ModeNote = modeNote; }
        }

        private static readonly GtxCardSpec[] GtxCardCatalog = new[]
        {
            new GtxCardSpec("GTX 1650", "4 GB", false, "No-RT (Turing, no meshemu)"),
            new GtxCardSpec("GTX 1650 Super", "4 GB", false, "No-RT (Turing, no meshemu)"),
            new GtxCardSpec("GTX 1660 / Super / Ti", "6 GB", false, "No-RT (Turing, no meshemu)"),
            new GtxCardSpec("GTX 1050 / 1050 Ti", "4 GB", true, "Legacy + meshemu (Pascal)"),
            new GtxCardSpec("GTX 1060 3 GB", "4 GB", true, "Legacy + meshemu (Pascal)"),
            new GtxCardSpec("GTX 1060 6 GB", "6 GB", true, "Legacy + meshemu (Pascal)"),
            new GtxCardSpec("GTX 1070 / 1070 Ti", "8 GB+", true, "Legacy + meshemu (Pascal)"),
            new GtxCardSpec("GTX 1080 / 1080 Ti", "8 GB+", true, "Legacy + meshemu (Pascal)")
        };

        private static GtxCardSpec FindGtxCard(string name)
        {
            foreach (GtxCardSpec s in GtxCardCatalog)
                if (string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase)) return s;
            return GtxCardCatalog[0];
        }

        // PC Setup Page
        private Label _lblSetupSummary, _lblGpuPrefVal, _lblSavesVal, _lblCacheVal;
        private AccentButton _btnFixAllSetup;
        private Label _lblMfgVal;
        private AccentButton _btnDlMfg;

        // Settings Sub-tabs (4 clean tabs: Display & Upscaling, Graphics, Controls, Engine INI)
        private AccentButton _subBtnGfx, _subBtnUp, _subBtnCtrl, _subBtnAdv;
        private Panel _subGfx, _subUp, _subCtrl, _subAdv;
        private Label _lblAutoSaved;

        // Display & Upscaling Controls
        private SegmentedControl _segUpscaler, _segReflex;
        private ModernDropdown _ddScale, _ddDlssPreset, _ddFgGen, _ddFgBackend, _ddSharpening, _ddRrPreset;
        private AccentButton _btnDlDlss, _btnDlFsr, _btnDlXess, _btnDlReflex, _btnDlReflex2;
        private ToggleSwitch _tgReflex2, _tgDlssRr;
        private Label _lblUpscalerRuntimeState;
        private SettingRowPanel _upFgBackendRow;

        // Controls
        private SegmentedControl _segPrompts, _segControlsMode, _segMouseCamera, _segMapMouse;
        private ToggleSwitch _tgDualSense;

        // Display & Launcher + Engine INI
        private FlowLayoutPanel _gfxListHost, _advListHost;
        private TextBox _txtAdvSearch;
        private readonly List<SettingRowPanel> _iniRows = new List<SettingRowPanel>();
        private readonly Dictionary<string, AccentButton> _advCatButtons = new Dictionary<string, AccentButton>();
        private SegmentedControl _segConsole, _segDisplayMode, _segForceAf, _segAfterLaunch;
        private ModernDropdown _ddStreamBudget;
        private ToggleSwitch _tgOpt4Gb, _tgOpt6Gb, _tgRt, _tgSkipIntro, _tgHdr, _tgForce60, _tgNoTearing, _tgTrainer, _tgStrictAlias;
        private Label _lblGameDirVal, _lblNvHeapVal, _lblPagefileVal, _lblDiskVal, _lblAdvUpdateVal;
        private AccentButton _btnNvHeap, _btnPagefile, _btnAdvCheckUpdate;

        // Logs
        private TextBox _txtConsole;

        private readonly List<Label> _mutedLabels = new List<Label>();
        private readonly List<Label> _titleLabels = new List<Label>();
        private readonly ToolTip _toolTip = new ToolTip();
        private string _importedSaveNotice = "";

        public LauncherForm()
        {
            _larpRoot = ResolveLarpRoot();
            _configPath = Path.Combine(_larpRoot, "daru-config.ini");
            _gpu = NativeApi.DetectPrimaryGpu();
            _nativeRes = NativeApi.GetCurrentResolution();
            _nativeHz = NativeApi.GetCurrentHz();
            _logicalCores = Environment.ProcessorCount;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) { _dpi = Math.Max(1.0f, g.DpiX / 96.0f); }

            bool isFreshInstall = !File.Exists(_configPath);
            _cfg = LauncherConfig.Load(_configPath, _gpu, _nativeRes);
            _pal = _cfg.Theme == "light" ? Palette.Light() : Palette.Dark();
            _gameDir = LoadGameDir();
            TryAutoImportAppDataSaves();

            AutoScaleMode = AutoScaleMode.None;
            Text = "Daru Launcher";
            Size = Z(1136, 680);
            MinimumSize = Z(1080, 640);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.1f);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildLayout();
            if (isFreshInstall) ApplyDaruPreset("720p-2x", _gpu.Is6GbVram ? "6 GB" : "4 GB", false);
            PopulateControls();
            LoadIniRows();
            RefreshReadiness();
            ApplyTheme();
            SwitchPage("Play");

            Shown += (s, e) => { _btnPlay.Focus(); StartNvHeapCheckAsync(); CheckForUpdatesAsync(false); if (!_cfg.HideWelcomeGuide) ShowWelcomeGuide(); };
            Activated += (s, e) => { if (GetFreeDiskGb(_larpRoot) != _lastCheckedFreeDiskGb) RefreshReadiness(); };
            FormClosing += (s, e) => { RadioDispose(); StopHidingPreloadWindow(); StopDiskWatchTimer(); if (_activeKind == "preload" && _activeProc != null) { try { if (!_activeProc.HasExited) StopActiveProcess(); } catch { } } RestoreDisplayIfSwitched(); CloseLogWriter(); };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeApi.SetTitleBarTheme(Handle, _pal.IsDark);
            RegisterRadioHotkeys();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312) // WM_HOTKEY
            {
                int id = m.WParam.ToInt32();
                if (id == 9001) RadioTogglePlay();
                else if (id == 9002) RadioStep(1);
                else if (id == 9003) RadioStep(-1);
                else if (id == 9004) RadioAdjustVolume(0.1);
                else if (id == 9005) RadioAdjustVolume(-0.1);
                else if (_radioHotkeyIdToPlaylist.ContainsKey(id))
                {
                    RadioSelectPlaylist(_radioHotkeyIdToPlaylist[id], true);
                }
                return;
            }
            base.WndProc(ref m);
        }

        private string RadioDir() { return Path.Combine(_larpRoot, "radio"); }
        private string RadioIniPath() { return Path.Combine(_larpRoot, "radio-playlists.ini"); }

        private string RadioPlaylistDir(string name)
        {
            return string.IsNullOrEmpty(name) ? RadioDir() : Path.Combine(RadioDir(), name);
        }

        private static uint ParseRadioHotkeyVk(string label)
        {
            if (string.IsNullOrEmpty(label) || label == "None") return 0;
            if (label.StartsWith("Ctrl+Alt+") && label.Length == 10 && char.IsDigit(label[9])) return (uint)label[9];
            if (label == "Ctrl+Alt+F7") return 0x76;
            if (label == "Ctrl+Alt+F8") return 0x77;
            if (label == "Ctrl+Alt+F9") return 0x78;
            if (label == "Ctrl+Alt+F10") return 0x79;
            return 0;
        }

        private void LoadRadioHotkeysIni()
        {
            _radioPlaylistHotkeys.Clear();
            string p = RadioIniPath();
            if (!File.Exists(p)) return;
            try
            {
                foreach (string raw in File.ReadAllLines(p, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("[")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = line.Substring(eq + 1).Trim();
                    if (k == "__default__") k = "";
                    if (!string.IsNullOrEmpty(v) && v != "None") _radioPlaylistHotkeys[k] = v;
                }
            }
            catch { }
        }

        private void SaveRadioHotkeysIni()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("; Daru Radio playlist hotkeys");
                sb.AppendLine("[hotkeys]");
                foreach (var kv in _radioPlaylistHotkeys)
                    if (!string.IsNullOrEmpty(kv.Value) && kv.Value != "None")
                        sb.AppendLine((string.IsNullOrEmpty(kv.Key) ? "__default__" : kv.Key) + " = " + kv.Value);
                File.WriteAllText(RadioIniPath(), sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        private void UnregisterAllRadioHotkeys()
        {
            if (IsHandleCreated)
            {
                for (int id = 9001; id <= 9005; id++) try { NativeApi.UnregisterHotKey(Handle, id); } catch { }
                foreach (int id in _radioHotkeyIdToPlaylist.Keys) try { NativeApi.UnregisterHotKey(Handle, id); } catch { }
            }
            _radioHotkeyIdToPlaylist.Clear();
        }

        private void RegisterRadioHotkeys()
        {
            if (!IsHandleCreated) return;
            UnregisterAllRadioHotkeys();
            const uint MOD_ALT_CTRL = 0x0001 | 0x0002;
            NativeApi.RegisterHotKey(Handle, 9001, MOD_ALT_CTRL, 0x20); // Space
            NativeApi.RegisterHotKey(Handle, 9002, MOD_ALT_CTRL, 0x27); // Right
            NativeApi.RegisterHotKey(Handle, 9003, MOD_ALT_CTRL, 0x25); // Left
            NativeApi.RegisterHotKey(Handle, 9004, MOD_ALT_CTRL, 0x26); // Up
            NativeApi.RegisterHotKey(Handle, 9005, MOD_ALT_CTRL, 0x28); // Down
            LoadRadioHotkeysIni();
            int nextId = 9100;
            foreach (var kv in _radioPlaylistHotkeys)
            {
                uint vk = ParseRadioHotkeyVk(kv.Value);
                if (vk == 0 || nextId > 9199) continue;
                if (NativeApi.RegisterHotKey(Handle, nextId, MOD_ALT_CTRL, vk))
                    _radioHotkeyIdToPlaylist[nextId++] = kv.Key;
            }
        }

        private void RefreshRadioLists()
        {
            string root = RadioDir();
            try { Directory.CreateDirectory(root); } catch { }
            LoadRadioHotkeysIni();
            _radioPlaylists = new List<string> { "" }; // "" = root radio\
            if (Directory.Exists(root))
                _radioPlaylists.AddRange(Directory.GetDirectories(root).Select(Path.GetFileName).OrderBy(n => n, StringComparer.OrdinalIgnoreCase));
            if (!_radioPlaylists.Contains(_radioActivePlaylist, StringComparer.OrdinalIgnoreCase)) _radioActivePlaylist = "";
            RadioScan();

            if (_lstRadioPlaylists != null)
            {
                _radioUiLoading = true;
                try
                {
                    _lstRadioPlaylists.Items.Clear();
                    int selIdx = 0;
                    for (int i = 0; i < _radioPlaylists.Count; i++)
                    {
                        string pl = _radioPlaylists[i];
                        string disp = string.IsNullOrEmpty(pl) ? "Default (radio\\)" : pl;
                        string hk;
                        if (_radioPlaylistHotkeys.TryGetValue(pl, out hk) && !string.IsNullOrEmpty(hk)) disp += "  [" + hk + "]";
                        _lstRadioPlaylists.Items.Add(disp);
                        if (string.Equals(pl, _radioActivePlaylist, StringComparison.OrdinalIgnoreCase)) selIdx = i;
                    }
                    if (_lstRadioPlaylists.Items.Count > 0) _lstRadioPlaylists.SelectedIndex = selIdx;
                }
                finally { _radioUiLoading = false; }
            }
            if (_lstRadioTracks != null)
            {
                _radioUiLoading = true;
                try
                {
                    _lstRadioTracks.Items.Clear();
                    foreach (string f in _radioTracks) _lstRadioTracks.Items.Add(Path.GetFileName(f));
                    if (_radioIndex >= 0 && _radioIndex < _lstRadioTracks.Items.Count) _lstRadioTracks.SelectedIndex = _radioIndex;
                }
                finally { _radioUiLoading = false; }
            }
            if (_ddRadioHotkey != null)
            {
                _radioUiLoading = true;
                try
                {
                    string hk;
                    _ddRadioHotkey.SelectedValue = (_radioPlaylistHotkeys.TryGetValue(_radioActivePlaylist, out hk) && !string.IsNullOrEmpty(hk)) ? hk : "None";
                }
                finally { _radioUiLoading = false; }
            }
            UpdateRadioUi(null);
        }

        private void RadioSelectPlaylist(string plName, bool autoPlay)
        {
            _radioActivePlaylist = plName ?? "";
            _radioIndex = 0;
            RadioScan();
            if (autoPlay && _radioTracks.Count > 0)
            {
                EnsureRadioPlayer();
                try { _radioPlayer.Open(new Uri(_radioTracks[0])); _radioPlayer.Play(); _radioPlaying = true; }
                catch (Exception ex) { _radioPlaying = false; UpdateRadioUi("Error: " + ex.Message); return; }
            }
            RefreshRadioLists();
        }

        private void RadioScan()
        {
            string dir = RadioPlaylistDir(_radioActivePlaylist);
            try { Directory.CreateDirectory(dir); } catch { }
            _radioTracks = Directory.Exists(dir)
                ? Directory.GetFiles(dir).Where(f => RadioExts.Contains(Path.GetExtension(f).ToLowerInvariant())).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList()
                : new List<string>();
            if (_radioIndex >= _radioTracks.Count) _radioIndex = _radioTracks.Count - 1;
        }

        private void EnsureRadioPlayer()
        {
            if (_radioPlayer != null) return;
            _radioPlayer = new System.Windows.Media.MediaPlayer();
            _radioPlayer.Volume = _radioVolume;
            _radioPlayer.MediaEnded += (s, e) => BeginInvoke(new Action(() => RadioStep(1)));
            _radioPlayer.MediaFailed += (s, e) => BeginInvoke(new Action(() => { if (_radioTracks.Count > 1) RadioStep(1); else { _radioPlaying = false; UpdateRadioUi("Playback failed"); } }));
        }

        private void RadioTogglePlay()
        {
            if (_radioPlaying)
            {
                try { if (_radioPlayer != null) _radioPlayer.Pause(); } catch { }
                _radioPlaying = false;
                UpdateRadioUi(null);
                return;
            }
            RadioScan();
            if (_radioTracks.Count == 0) { UpdateRadioUi("No songs in this playlist — click Import Songs or drop files in radio\\"); return; }
            if (_radioIndex < 0) _radioIndex = 0;
            EnsureRadioPlayer();
            try
            {
                if (_radioPlayer.Source == null || !string.Equals(_radioPlayer.Source.LocalPath, _radioTracks[_radioIndex], StringComparison.OrdinalIgnoreCase))
                    _radioPlayer.Open(new Uri(_radioTracks[_radioIndex]));
                _radioPlayer.Play();
                _radioPlaying = true;
            }
            catch (Exception ex) { _radioPlaying = false; UpdateRadioUi("Error: " + ex.Message); return; }
            UpdateRadioUi(null);
        }

        private void RadioPlayIndex(int idx)
        {
            RadioScan();
            if (idx < 0 || idx >= _radioTracks.Count) return;
            _radioIndex = idx;
            EnsureRadioPlayer();
            try { _radioPlayer.Open(new Uri(_radioTracks[_radioIndex])); _radioPlayer.Play(); _radioPlaying = true; }
            catch (Exception ex) { _radioPlaying = false; UpdateRadioUi("Error: " + ex.Message); return; }
            UpdateRadioUi(null);
        }

        private void RadioStep(int delta)
        {
            RadioScan();
            if (_radioTracks.Count == 0) { _radioPlaying = false; UpdateRadioUi("No songs in this playlist"); return; }
            _radioIndex = (_radioShuffle && _radioTracks.Count > 1)
                ? _radioRng.Next(_radioTracks.Count)
                : ((_radioIndex < 0 ? 0 : _radioIndex) + delta + _radioTracks.Count) % _radioTracks.Count;
            RadioPlayIndex(_radioIndex);
            if (_lstRadioTracks != null && _radioIndex < _lstRadioTracks.Items.Count)
            {
                _radioUiLoading = true;
                try { _lstRadioTracks.SelectedIndex = _radioIndex; } finally { _radioUiLoading = false; }
            }
        }

        private void RadioAdjustVolume(double delta)
        {
            _radioVolume = Math.Max(0.0, Math.Min(1.0, Math.Round(_radioVolume + delta, 1)));
            if (_radioPlayer != null) _radioPlayer.Volume = _radioVolume;
            UpdateRadioUi(null);
        }

        private void UpdateRadioUi(string overrideText)
        {
            if (_btnRadioPlay != null) { _btnRadioPlay.Text = _radioPlaying ? "Pause" : "Play"; _btnRadioPlay.Primary = _radioPlaying; _btnRadioPlay.Invalidate(); }
            if (_btnRadioShuffle != null) { _btnRadioShuffle.Text = _radioShuffle ? "Shuffle: ON" : "Shuffle: OFF"; _btnRadioShuffle.Primary = _radioShuffle; _btnRadioShuffle.Invalidate(); }
            if (_lblRadioDesc == null) return;
            if (!string.IsNullOrEmpty(overrideText)) { _lblRadioDesc.Text = overrideText; return; }
            string pl = string.IsNullOrEmpty(_radioActivePlaylist) ? "Default" : _radioActivePlaylist;
            string track = (_radioIndex >= 0 && _radioIndex < _radioTracks.Count) ? Path.GetFileNameWithoutExtension(_radioTracks[_radioIndex]) : "No track";
            _lblRadioDesc.Text = (_radioPlaying ? "Playing [" : "Ready [") + pl + "]: " + track + string.Format("  \u00B7  {0}% vol  \u00B7  {1} song(s)", (int)(_radioVolume * 100), _radioTracks.Count);
        }

        private void RadioDispose()
        {
            UnregisterAllRadioHotkeys();
            if (_radioPlayer != null) { try { _radioPlayer.Stop(); _radioPlayer.Close(); } catch { } _radioPlayer = null; }
        }

        private void BuildRadioPage()
        {
            _pageRadio = new Panel { Dock = DockStyle.Fill, Visible = false };

            CardPanel hero = MakeCard(true, S(104));
            hero.Dock = DockStyle.Top;
            hero.Padding = new Padding(S(20), S(14), S(20), S(12));
            Label lblTitle = new Label { Text = "Daru Radio (Custom Playlists)", UseMnemonic = false, Location = P(20, 12), AutoSize = true, Font = new Font("Segoe UI", 13.0f, FontStyle.Bold) };
            _lblRadioDesc = new Label { Text = "Ready — import songs or drop files into radio\\", UseMnemonic = false, Location = P(20, 40), Size = Z(660, 20), AutoEllipsis = true, Font = new Font("Segoe UI", 9.0f) };
            _titleLabels.Add(lblTitle);
            _mutedLabels.Add(_lblRadioDesc);

            _btnRadioPrev = new AccentButton("\u25C0 Prev", false) { Location = P(20, 64), Size = Z(74, 30) };
            _btnRadioPlay = new AccentButton("Play", true) { Location = P(100, 64), Size = Z(84, 30) };
            _btnRadioNext = new AccentButton("Next \u25B6", false) { Location = P(190, 64), Size = Z(74, 30) };
            _btnRadioShuffle = new AccentButton("Shuffle: OFF", false) { Location = P(270, 64), Size = Z(102, 30) };
            AccentButton btnVolDn = new AccentButton("Vol -", false) { Location = P(378, 64), Size = Z(60, 30) };
            AccentButton btnVolUp = new AccentButton("Vol +", false) { Location = P(444, 64), Size = Z(60, 30) };
            AccentButton btnOpenDir = new AccentButton("Open Folder", false) { Location = P(512, 64), Size = Z(106, 30) };
            _btnRadioPrev.Click += (s, e) => RadioStep(-1);
            _btnRadioPlay.Click += (s, e) => RadioTogglePlay();
            _btnRadioNext.Click += (s, e) => RadioStep(1);
            _btnRadioShuffle.Click += (s, e) => { _radioShuffle = !_radioShuffle; UpdateRadioUi(null); };
            btnVolDn.Click += (s, e) => RadioAdjustVolume(-0.1);
            btnVolUp.Click += (s, e) => RadioAdjustVolume(0.1);
            btnOpenDir.Click += (s, e) => { string d = RadioPlaylistDir(_radioActivePlaylist); try { Directory.CreateDirectory(d); Process.Start("explorer.exe", d); } catch { } };
            hero.Controls.AddRange(new Control[] { lblTitle, _lblRadioDesc, _btnRadioPrev, _btnRadioPlay, _btnRadioNext, _btnRadioShuffle, btnVolDn, btnVolUp, btnOpenDir });

            CardPanel body = MakeCard(false, S(340));
            body.Dock = DockStyle.Fill;
            body.Padding = new Padding(S(20), S(14), S(20), S(14));

            Label lblPl = new Label { Text = "Playlists (each subfolder in radio\\)", UseMnemonic = false, Location = P(20, 12), AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
            Label lblTr = new Label { Text = "Songs in selected playlist (double-click to play)", UseMnemonic = false, Location = P(300, 12), AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold) };
            _titleLabels.Add(lblPl); _titleLabels.Add(lblTr);

            _lstRadioPlaylists = new ListBox { Location = P(20, 36), Size = Z(260, 175), IntegralHeight = false, Font = new Font("Segoe UI", 9.2f), BackColor = _pal.Surface, ForeColor = _pal.Fg, BorderStyle = BorderStyle.FixedSingle };
            _lstRadioTracks = new ListBox { Location = P(300, 36), Size = Z(380, 175), IntegralHeight = false, Font = new Font("Segoe UI", 9.2f), BackColor = _pal.Surface, ForeColor = _pal.Fg, BorderStyle = BorderStyle.FixedSingle };
            _lstRadioPlaylists.SelectedIndexChanged += (s, e) =>
            {
                if (_radioUiLoading || _lstRadioPlaylists.SelectedIndex < 0 || _lstRadioPlaylists.SelectedIndex >= _radioPlaylists.Count) return;
                RadioSelectPlaylist(_radioPlaylists[_lstRadioPlaylists.SelectedIndex], false);
            };
            _lstRadioTracks.DoubleClick += (s, e) => { if (_lstRadioTracks.SelectedIndex >= 0) RadioPlayIndex(_lstRadioTracks.SelectedIndex); };

            AccentButton btnNewPl = new AccentButton("New Playlist", true) { Location = P(20, 220), Size = Z(126, 30) };
            AccentButton btnDelPl = new AccentButton("Delete Playlist", false) { Location = P(154, 220), Size = Z(126, 30) };
            AccentButton btnImport = new AccentButton("Import Songs", true) { Location = P(300, 220), Size = Z(126, 30) };
            Label lblHk = new Label { Text = "Hotkey:", UseMnemonic = false, Location = P(438, 226), AutoSize = true, Font = new Font("Segoe UI", 9.0f) };
            _mutedLabels.Add(lblHk);
            _ddRadioHotkey = new ModernDropdown(RadioHotkeyChoices, _dpi, 146) { Location = P(492, 220) };
            _ddRadioHotkey.SelectedChanged += (s, e) =>
            {
                if (_radioUiLoading) return;
                string v = _ddRadioHotkey.SelectedValue ?? "None";
                if (v == "None") _radioPlaylistHotkeys.Remove(_radioActivePlaylist);
                else _radioPlaylistHotkeys[_radioActivePlaylist] = v;
                SaveRadioHotkeysIni();
                RegisterRadioHotkeys();
                RefreshRadioLists();
            };

            btnNewPl.Click += (s, e) =>
            {
                using (Form dlg = new Form { Text = "New Radio Playlist", Size = Z(340, 145), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, BackColor = _pal.BgElevated, ForeColor = _pal.Fg })
                {
                    Label l = new Label { Text = "Playlist name:", Location = P(16, 16), AutoSize = true };
                    TextBox tb = new TextBox { Location = P(16, 38), Size = Z(292, 26), BackColor = _pal.Surface, ForeColor = _pal.Fg };
                    Button ok = new Button { Text = "Create", DialogResult = DialogResult.OK, Location = P(152, 74), Size = Z(75, 28) };
                    Button cn = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = P(233, 74), Size = Z(75, 28) };
                    dlg.Controls.AddRange(new Control[] { l, tb, ok, cn });
                    dlg.AcceptButton = ok; dlg.CancelButton = cn;
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    string name = string.Concat((tb.Text ?? "").Trim().Where(ch => !Path.GetInvalidFileNameChars().Contains(ch)));
                    if (string.IsNullOrEmpty(name)) return;
                    try { Directory.CreateDirectory(RadioPlaylistDir(name)); _radioActivePlaylist = name; RefreshRadioLists(); } catch { }
                }
            };
            btnDelPl.Click += (s, e) =>
            {
                if (string.IsNullOrEmpty(_radioActivePlaylist)) { MessageBox.Show("Default (radio\\) cannot be deleted — delete its files from Explorer instead.", "Daru Radio", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
                if (MessageBox.Show("Delete playlist '" + _radioActivePlaylist + "' and its copied songs?", "Daru Radio", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                try { Directory.Delete(RadioPlaylistDir(_radioActivePlaylist), true); _radioPlaylistHotkeys.Remove(_radioActivePlaylist); SaveRadioHotkeysIni(); _radioActivePlaylist = ""; RegisterRadioHotkeys(); RefreshRadioLists(); } catch (Exception ex) { MessageBox.Show(ex.Message, "Daru Radio"); }
            };
            btnImport.Click += (s, e) =>
            {
                using (OpenFileDialog ofd = new OpenFileDialog { Title = "Import Songs to Playlist", Multiselect = true, Filter = "Audio Files|*.mp3;*.wav;*.m4a;*.wma;*.aac;*.flac|All Files|*.*" })
                {
                    if (ofd.ShowDialog(this) != DialogResult.OK) return;
                    string dstDir = RadioPlaylistDir(_radioActivePlaylist);
                    Directory.CreateDirectory(dstDir);
                    int n = 0;
                    foreach (string f in ofd.FileNames)
                    {
                        try { File.Copy(f, Path.Combine(dstDir, Path.GetFileName(f)), true); n++; } catch { }
                    }
                    RefreshRadioLists();
                    UpdateRadioUi("Imported " + n + " song(s) into " + (string.IsNullOrEmpty(_radioActivePlaylist) ? "Default" : _radioActivePlaylist));
                }
            };

            Label lblGuide = new Label
            {
                Text = "How to use while driving (no alt-tab):\n" +
                       "\u2022 Ctrl+Alt+Space: Play / Pause    \u00B7    Ctrl+Alt+\u2190 / \u2192: Prev / Next    \u00B7    Ctrl+Alt+\u2191 / \u2193: Volume \u00B110%\n" +
                       "\u2022 Assign Ctrl+Alt+1..9 or F7..F10 above to jump straight into a playlist.\n" +
                       "\u2022 Set in-game Audio \u2192 Radio/Music Volume to 0 once so SFX stays 100% while your music plays.\n" +
                       "\u2022 Supported: .mp3, .wav, .m4a, .wma, .aac (.flac requires Windows FLAC codec).",
                UseMnemonic = false, Location = P(20, 262), Size = Z(660, 88), Font = new Font("Segoe UI", 8.6f)
            };
            _mutedLabels.Add(lblGuide);

            body.Controls.AddRange(new Control[] { lblPl, lblTr, _lstRadioPlaylists, _lstRadioTracks, btnNewPl, btnDelPl, btnImport, lblHk, _ddRadioHotkey, lblGuide });
            _pageRadio.Controls.Add(body);
            _pageRadio.Controls.Add(MakeSpacer(S(10)));
            _pageRadio.Controls.Add(hero);
        }

        private static string ResolveLarpRoot()
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            if (File.Exists(Path.Combine(exeDir, @"bin\larp.exe"))) return exeDir;
            string parent = Directory.GetParent(exeDir) != null ? Directory.GetParent(exeDir).FullName : exeDir;
            if (File.Exists(Path.Combine(parent, @"bin\larp.exe"))) return parent;
            if (File.Exists(@"D:\Larp\bin\larp.exe")) return @"D:\Larp";
            return exeDir;
        }

        private string LoadGameDir()
        {
            string f = Path.Combine(_larpRoot, "game-dir.txt");
            if (!File.Exists(f)) return "";
            try
            {
                foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                {
                    string t = line.Trim().Trim('"').TrimEnd('\\');
                    if (t.Length > 0) return t;
                }
            }
            catch { }
            return "";
        }

        // ====================================================================
        // Main Shell: Daru Left Vertical Rail + Studio Workspace (Distinct from AMER)
        // ====================================================================
        private void BuildLayout()
        {
            _topBar = new Panel { Dock = DockStyle.Left, Width = S(188) };
            _topBar.Paint += (s, e) =>
            {
                using (LinearGradientBrush edge = new LinearGradientBrush(
                    new Point(0, 0), new Point(0, Math.Max(1, _topBar.Height)),
                    _pal.Accent, _pal.AccentDark))
                    e.Graphics.FillRectangle(edge, _topBar.Width - Math.Max(2, S(2)), 0, Math.Max(2, S(2)), _topBar.Height);
            };

            _brandLogoPanel = new Panel { Location = P(56, 22), Size = Z(76, 76) };
            _brandLogoPanel.Paint += (s, e) => Gfx.DrawAmerEmblem(e.Graphics, new Rectangle(0, 0, _brandLogoPanel.Width, _brandLogoPanel.Height), _pal, S(16));

            _lblBrandMain = new Label
            {
                Text = "DARU",
                Location = P(12, 108),
                Size = Z(164, 26),
                TextAlign = ContentAlignment.MiddleCenter,
                Visible = true,
                Font = new Font("Segoe UI", 15.0f, FontStyle.Bold)
            };
            _titleLabels.Add(_lblBrandMain);

            _lblVersionCaption = new Label
            {
                Text = "LAUNCHER  \u00B7  v" + AppVersion,
                Location = P(12, 135),
                Size = Z(164, 18),
                TextAlign = ContentAlignment.MiddleCenter,
                Tag = "brand_gold",
                Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", 7.8f, FontStyle.Bold)
            };
            _lblVersionCaption.Click += (s, e) => OnCheckUpdateClicked();

            _navPlay = new NavButton("play", "Play", _dpi, 168) { Location = P(10, 178) };
            _navMods = new NavButton("mods", "Mods", _dpi, 168) { Location = P(10, 220) };
            _navSetup = new NavButton("setup", "Setup", _dpi, 168) { Location = P(10, 262) };
            _navSettings = new NavButton("settings", "Settings", _dpi, 168) { Location = P(10, 304) };
            _navLogs = new NavButton("logs", "Logs", _dpi, 168) { Location = P(10, 346) };
            _navGtx = new NavButton("gtx", "GTX Cards", _dpi, 168) { Location = P(10, 388) };
            _navRadio = new NavButton("radio", "Radio", _dpi, 168) { Location = P(10, 430) };

            _navPlay.Click += (s, e) => SwitchPage("Play");
            _navMods.Click += (s, e) => { RefreshModsList(); SwitchPage("Mods"); };
            _navSetup.Click += (s, e) => { RefreshReadiness(); SwitchPage("Setup"); };
            _navSettings.Click += (s, e) => SwitchPage("Settings");
            _navLogs.Click += (s, e) => SwitchPage("Logs");
            _navGtx.Click += (s, e) => { RefreshGtxPageUi(); SwitchPage("Gtx"); };
            _navRadio.Click += (s, e) => { RefreshRadioLists(); SwitchPage("Radio"); };

            _btnCheckUpdate = new AccentButton("Check Update") { Location = P(14, 560), Size = Z(160, 30) };
            _btnCheckUpdate.Click += (s, e) => OnCheckUpdateClicked();
            _btnThemeToggle = new AccentButton("Theme: Dark") { Location = P(14, 598), Size = Z(160, 30) };
            _btnThemeToggle.Click += (s, e) =>
            {
                _cfg.Theme = _pal.IsDark ? "light" : "dark";
                _pal = _cfg.Theme == "light" ? Palette.Light() : Palette.Dark();
                SaveConfigSilent();
                ApplyTheme();
            };

            _topBar.Controls.AddRange(new Control[] { _brandLogoPanel, _lblBrandMain, _lblVersionCaption, _navPlay, _navMods, _navSetup, _navSettings, _navLogs, _navGtx, _navRadio, _btnCheckUpdate, _btnThemeToggle });
            _topBar.Resize += (s, e) =>
            {
                _btnThemeToggle.Top = Math.Max(S(482), _topBar.ClientSize.Height - _btnThemeToggle.Height - S(16));
                _btnCheckUpdate.Top = _btnThemeToggle.Top - _btnCheckUpdate.Height - S(8);
            };

            _bottomBar = new Panel { Dock = DockStyle.Bottom, Height = S(30), Padding = new Padding(S(16), 0, S(16), 0) };
            _bottomBar.Paint += (s, e) =>
            {
                using (Pen p = new Pen(_pal.Border, 1)) e.Graphics.DrawLine(p, 0, 0, _bottomBar.Width, 0);
            };
            _lblFactsBar = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, Font = new Font("Segoe UI", 8.0f) };
            _lblReadinessPill = new Label { Dock = DockStyle.Right, Width = S(235), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.1f, FontStyle.Bold), Cursor = Cursors.Hand, Tag = "status_ok", Text = "\u25CF  Ready" };
            _lblReadinessPill.Click += (s, e) => { RefreshReadiness(); SwitchPage("Setup"); };
            _mutedLabels.Add(_lblFactsBar);
            _bottomBar.Controls.Add(_lblFactsBar);
            _bottomBar.Controls.Add(_lblReadinessPill);

            _updateBanner = new Panel { Dock = DockStyle.Top, Height = S(36), Visible = false, Padding = new Padding(S(16), 0, S(16), 0), Cursor = Cursors.Hand };
            _updateBanner.Paint += (s, e) =>
            {
                using (SolidBrush bg = new SolidBrush(_pal.Accent)) e.Graphics.FillRectangle(bg, _updateBanner.ClientRectangle);
            };
            _lblUpdateBanner = new Label { Dock = DockStyle.Fill, Text = "", TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 8.8f, FontStyle.Bold), ForeColor = Color.FromArgb(13, 15, 20), BackColor = Color.Transparent, Cursor = Cursors.Hand };
            _lblUpdateBanner.Click += (s, e) => OnUpdateBannerClicked();
            _btnUpdateBannerAction = new AccentButton("Update Now") { Dock = DockStyle.Right, Width = S(116), Margin = new Padding(0, S(5), 0, S(5)) };
            _btnUpdateBannerAction.Click += (s, e) => OnUpdateBannerClicked();
            _updateBanner.Controls.Add(_lblUpdateBanner);
            _updateBanner.Controls.Add(_btnUpdateBannerAction);
            _updateBanner.Click += (s, e) => OnUpdateBannerClicked();

            _contentHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(S(20), S(16), S(20), S(14)) };
            BuildPlayPage();
            BuildModsPage();
            BuildSetupPage();
            BuildSettingsPage();
            BuildLogsPage();
            BuildGtxPage();
            BuildRadioPage();

            _contentHost.Controls.AddRange(new Control[] { _pagePlay, _pageMods, _pageSetup, _pageSettings, _pageLogs, _pageGtx, _pageRadio });
            Controls.Add(_contentHost);
            Controls.Add(_updateBanner);
            Controls.Add(_bottomBar);
            Controls.Add(_topBar);
        }

        private Panel MakeStudioRow(string title, string desc, Control ctrl, out Label descLbl)
        {
            Panel row = new Panel { Dock = DockStyle.Top, Height = S(66), Padding = new Padding(S(18), S(10), S(18), S(10)), BackColor = _pal.BgElevated };
            row.Paint += (s, e) =>
            {
                using (Pen div = new Pen(_pal.Border, 1f))
                    e.Graphics.DrawLine(div, S(18), row.Height - 1, row.Width - S(18), row.Height - 1);
            };
            Label lblTitle = new Label { Text = title, UseMnemonic = false, Location = P(18, 12), Size = Z(280, 22), Font = new Font("Segoe UI", 9.6f, FontStyle.Bold), AutoEllipsis = true };
            _titleLabels.Add(lblTitle);
            descLbl = new Label { Text = desc, UseMnemonic = false, Location = P(18, 35), Size = Z(360, 18), Font = new Font("Segoe UI", 8.0f), AutoEllipsis = true };
            _mutedLabels.Add(descLbl);
            Label capDesc = descLbl;
            ctrl.Top = Math.Max(S(10), (row.Height - ctrl.Height) / 2);
            row.Controls.AddRange(new Control[] { lblTitle, descLbl, ctrl });
            row.Resize += (s, e) =>
            {
                ctrl.Left = Math.Max(S(240), row.ClientSize.Width - ctrl.Width - S(18));
                ctrl.Top = Math.Max(S(8), (row.ClientSize.Height - ctrl.Height) / 2);
                int textW = Math.Max(S(160), ctrl.Left - S(32));
                lblTitle.Width = textW;
                capDesc.Width = textW;
            };
            return row;
        }

        // ====================================================================
        // Page 1: PLAY (Compact Launch Strip + 2x3 Tuning Grid)
        // ====================================================================
        private void BuildPlayPage()
        {
            _pagePlay = new Panel { Dock = DockStyle.Fill };

            // 1. Compact Action Hero Strip
            _cardHero = MakeCard(true, S(88));
            _cardHero.Dock = DockStyle.Top;

            Label lblHero = new Label { Text = "Grand Theft Auto VI", Location = P(20, 15), AutoSize = true, Font = new Font("Segoe UI", 14.0f, FontStyle.Bold) };
            _titleLabels.Add(lblHero);

            _lblHeroStatus = new Label { Text = "", Location = P(20, 46), Size = Z(430, 18), AutoEllipsis = true, Font = new Font("Segoe UI", 8.4f) };
            _progPreload = new ProgressBar { Location = P(20, 68), Size = Z(280, 7), Style = ProgressBarStyle.Continuous, Visible = false };
            _lblPreloadStat = new Label { Text = "", Location = P(310, 62), Size = Z(140, 18), Font = new Font("Segoe UI", 8.1f), Visible = false };
            _mutedLabels.Add(_lblHeroStatus);
            _mutedLabels.Add(_lblPreloadStat);

            _btnMissingFix = new AccentButton("Fix Setup") { Location = P(450, 27), Size = Z(142, 34), Visible = false };
            _btnMissingFix.Click += (s, e) => HandleMissingFixClick();

            _btnPreload = new AccentButton("Fast Compile") { Location = P(510, 27), Size = Z(116, 34) };
            _btnPreload.Click += (s, e) => LaunchGame(true, true);

            _btnFullCompile = new AccentButton("Full Compile") { Location = P(632, 27), Size = Z(108, 34) };
            _btnFullCompile.Click += (s, e) => LaunchGame(true, false);

            _btnPlay = new AccentButton("\u25B6   PLAY", true) { Location = P(744, 24), Size = Z(148, 40) };
            _btnPlay.Click += (s, e) => LaunchGame(false, true);

            _btnStop = new AccentButton("\u25A0  STOP") { Location = P(744, 24), Size = Z(148, 40), DangerStyle = true, Visible = false };
            _btnStop.Click += (s, e) => StopActiveProcess();

            _cardHero.Controls.AddRange(new Control[] { lblHero, _lblHeroStatus, _progPreload, _lblPreloadStat, _btnMissingFix, _btnPreload, _btnFullCompile, _btnPlay, _btnStop });
            _cardHero.Resize += (s, e) =>
            {
                int r = _cardHero.ClientSize.Width - S(18);
                _btnPlay.Left = r - _btnPlay.Width;
                _btnStop.Left = _btnPlay.Left;
                _btnFullCompile.Left = _btnPlay.Left - _btnFullCompile.Width - S(8);
                _btnPreload.Left = _btnFullCompile.Left - _btnPreload.Width - S(8);
                _btnMissingFix.Left = _btnPreload.Left - _btnMissingFix.Width - S(8);
                _lblHeroStatus.Width = Math.Max(S(180), _btnMissingFix.Left - S(28));
            };

            // 2. Flat Full-Width Studio Console Rows (distinct from AMER's 2x3 bento cards)
            CardPanel studioDeck = MakeCard(false, S(404));
            studioDeck.Dock = DockStyle.Fill;
            studioDeck.Padding = new Padding(S(2));
            Panel rowsContainer = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = _pal.BgElevated };
            studioDeck.Controls.Add(rowsContainer);
            _bentoGrid = null;

            List<string> resItems = new List<string> {
                string.Format("{0}x{1}", _nativeRes.Width, _nativeRes.Height),
                "3840x2160", "3440x1440", "2560x1600", "2560x1440", "1920x1200", "1920x1080",
                "1680x1050", "1664x936", "1600x900", "1280x800", "1280x720",
                "1152x648", "1024x576", "960x544", "848x480", "800x448", "640x368"
            }.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var savedResolutions = (_cfg.CustomResolutions ?? "").Split(',')
                .Select(v => v.Trim()).Where(IsValidCustomResolution)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (IsValidCustomResolution(_cfg.Resolution) &&
                !resItems.Contains(_cfg.Resolution, StringComparer.OrdinalIgnoreCase) &&
                !savedResolutions.Contains(_cfg.Resolution, StringComparer.OrdinalIgnoreCase))
                savedResolutions.Add(_cfg.Resolution);
            foreach (string saved in savedResolutions)
                if (!resItems.Contains(saved, StringComparer.OrdinalIgnoreCase)) resItems.Add(saved);
            _cfg.CustomResolutions = string.Join(",", savedResolutions);
            _qRes = new ModernDropdown(resItems, _dpi, 186, true);
            _qRt = new ToggleSwitch(_dpi);
            _qFps = new SegmentedControl(new[] { "30", "40", "60", "Uncap" }, _dpi);
            _qConsole = new SegmentedControl(new[] { "Series S", "Series X" }, _dpi);
            _qConsole.Width = S(172);
            _qUpscaler = new SegmentedControl(new[] { "dlss", "fsr", "xess", "dittosr", "off" }, _dpi);
            _qScale = new ModernDropdown(new[] { "0.333", "0.40", "0.50", "0.5333", "0.58", "0.667", "0.77", "1.00" }, _dpi, 116, true);
            _qFg = new SegmentedControl(new[] { "off", "2x", "3x", "4x", "5x", "6x" }, _dpi);
            _qTex = new SegmentedControl(new[] { "full", "1 level down", "2 levels down" }, _dpi);
            string[] densitySteps = { "0%", "25%", "40%", "50%", "75%", "100%", "125%", "150%" };
            _qCrowd = new ModernDropdown(densitySteps, _dpi, 90);
            _qTraffic = new ModernDropdown(densitySteps, _dpi, 90);
            _qOpt4Gb = new ToggleSwitch(_dpi);
            _qOpt6Gb = new ToggleSwitch(_dpi);
            _qGtxMode = new ToggleSwitch(_dpi);
            _qFgBackend = new ModernDropdown(new[] { "Auto", "dlss", "dlss-mfg", "mvfg", "fsr", "xess", "ditto" }, _dpi, 112);

            Panel fpsConsoleBox = new Panel { Size = new Size(_qFps.Width + _qConsole.Width + S(8), _qFps.Height), BackColor = Color.Transparent };
            _qFps.Location = new Point(0, 0);
            _qConsole.Location = new Point(_qFps.Width + S(8), 0);
            fpsConsoleBox.Controls.AddRange(new Control[] { _qFps, _qConsole });

            Panel fgBox = new Panel { Size = new Size(_qFg.Width + _qFgBackend.Width + S(8), _qFg.Height), BackColor = Color.Transparent };
            _qFg.Location = new Point(0, 0);
            _qFgBackend.Location = new Point(_qFg.Width + S(8), 0);
            fgBox.Controls.AddRange(new Control[] { _qFg, _qFgBackend });

            Panel upBox = new Panel { Size = new Size(_qUpscaler.Width + _qScale.Width + S(8), _qUpscaler.Height), BackColor = Color.Transparent };
            _qUpscaler.Location = new Point(0, 0);
            _qScale.Location = new Point(_qUpscaler.Width + S(8), 0);
            upBox.Controls.AddRange(new Control[] { _qUpscaler, _qScale });

            Panel resRtBox = new Panel { Size = Z(396, 32), BackColor = Color.Transparent };
            _qRes.Location = P(0, 1);
            Label lblRtCompact = new Label { Text = "RT", UseMnemonic = false, AutoSize = false, Size = Z(28, 30), Location = P(190, 1), TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 9.6f, FontStyle.Bold) };
            _titleLabels.Add(lblRtCompact);
            _qRt.Left = S(222);
            _qRt.Top = S(4);
            _lblRtStatus = new Label { Text = GetRtShortStatus(), UseMnemonic = false, AutoSize = false, Size = Z(124, 32), Location = P(272, 0), TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 8.8f, FontStyle.Bold), AutoEllipsis = true };
            _titleLabels.Add(_lblRtStatus);
            resRtBox.Controls.AddRange(new Control[] { _qRes, lblRtCompact, _qRt, _lblRtStatus });

            Panel popBox = new Panel { Size = Z(292, 32), BackColor = Color.Transparent };
            Label lblNpc = new Label { Text = "NPC", UseMnemonic = false, AutoSize = false, Size = Z(36, 30), Location = P(0, 1), TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.6f, FontStyle.Bold) };
            _titleLabels.Add(lblNpc);
            _qCrowd.Location = P(40, 1);
            Label lblCar = new Label { Text = "Traffic", UseMnemonic = false, AutoSize = false, Size = Z(48, 30), Location = P(140, 1), TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.6f, FontStyle.Bold) };
            _titleLabels.Add(lblCar);
            _qTraffic.Location = P(192, 1);
            popBox.Controls.AddRange(new Control[] { lblNpc, _qCrowd, lblCar, _qTraffic });

            Label d2, d3, d5, dPop;
            _qGpuMode = new ModernDropdown(new[] { "Auto", "Standard (RTX / RX 6000+)", "No-RT (GTX 16xx)", "Legacy (GTX 10xx)" }, _dpi, 114) { Pal = _pal, Top = S(1) };
            _qGpuMode.SelectedChanged += (s, e) => { if (!_loadingUi) ApplyGpuModeChange(_qGpuMode.SelectedValue, true); };
            Panel gpuOptBox = new Panel { Size = Z(498, 32), BackColor = Color.Transparent };
            Label lbl4GbCompact = new Label { Text = "4GB", UseMnemonic = false, AutoSize = false, Size = Z(32, 30), Location = P(118, 1), TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.6f, FontStyle.Bold) };
            _titleLabels.Add(lbl4GbCompact);
            _qOpt4Gb.Left = S(152);
            _qOpt4Gb.Top = S(4);
            Label lbl6GbCompact = new Label { Text = "6GB", UseMnemonic = false, AutoSize = false, Size = Z(32, 30), Location = P(198, 1), TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.6f, FontStyle.Bold) };
            _titleLabels.Add(lbl6GbCompact);
            _qOpt6Gb.Left = S(232);
            _qOpt6Gb.Top = S(4);
            Label lblGtxCompact = new Label { Text = "GTX", UseMnemonic = false, AutoSize = false, Size = Z(42, 30), Location = P(278, 1), TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.6f, FontStyle.Bold) };
            _titleLabels.Add(lblGtxCompact);
            _qGtxMode.Left = S(324);
            _qGtxMode.Top = S(4);
            _lbl6GbStatus = new Label { Text = Get6GbShortStatus(), UseMnemonic = false, AutoSize = false, Size = Z(118, 32), Location = P(376, 0), TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 8.0f, FontStyle.Bold), AutoEllipsis = true };
            _titleLabels.Add(_lbl6GbStatus);
            gpuOptBox.Controls.Add(_qGpuMode);
            gpuOptBox.Controls.Add(lbl4GbCompact);
            gpuOptBox.Controls.Add(_qOpt4Gb);
            gpuOptBox.Controls.Add(lbl6GbCompact);
            gpuOptBox.Controls.Add(_qOpt6Gb);
            gpuOptBox.Controls.Add(lblGtxCompact);
            gpuOptBox.Controls.Add(_qGtxMode);
            gpuOptBox.Controls.Add(_lbl6GbStatus);

            _btnSm86Main = new AccentButton("Install SM86 Frame Gen", true) { Size = Z(240, 38) };
            _btnSm86Main.Click += (s, e) => OnSm86ChipClicked();

            // DockStyle.Top stacks bottom-to-top, so add rows in reverse order.
            rowsContainer.Controls.Add(MakeStudioRow("SM86 Frame Gen (Optional \u00B7 6 GB+ recommended)", "Optional CUDA XeSS-FG / M-INT8 \u00B7 6 GB+ recommended (4 GB defaults to built-in XeSS FG)", _btnSm86Main, out _lblSm86RowDesc));
            rowsContainer.Controls.Add(MakeStudioRow("GPU Mode, VRAM (4 / 6 GB) & GTX", GetGpuModeSummaryDesc(), gpuOptBox, out _lblGpuTileDesc));
            rowsContainer.Controls.Add(MakeStudioRow("Crowd (NPC) & Traffic Density", "Spawn scale (0%-150%; 75% or lower saves VRAM & CPU)", popBox, out dPop));
            rowsContainer.Controls.Add(MakeStudioRow("Texture Detail", "1 level down on 4 GB \u00B7 full on 6 GB", _qTex, out d5));
            rowsContainer.Controls.Add(MakeStudioRow("Frame Generation", GetFgSummaryDesc(), fgBox, out _lblFgTileDesc));
            rowsContainer.Controls.Add(MakeStudioRow("Upscaler & Render Scale", "0.50 Performance \u00B7 0.58 Balanced \u00B7 0.667 Quality", upBox, out d3));
            rowsContainer.Controls.Add(MakeStudioRow("Frame Rate Cap & Console", "Target FPS ceiling & Xbox profile (Series S / X)", fpsConsoleBox, out d2));
            rowsContainer.Controls.Add(MakeStudioRow("Resolution & Ray Tracing", GetRtSummaryDesc(), resRtBox, out _lblResRtDesc));

            _qRes.SelectedChanged += (s, e) =>
            {
                if (_loadingUi) return;
                string v = (_qRes.SelectedValue ?? "").Trim();
                if (IsValidCustomResolution(v))
                {
                    if (!_qRes.Items.Contains(v, StringComparer.OrdinalIgnoreCase))
                    {
                        _qRes.Items.Add(v);
                        savedResolutions.Add(v);
                        _cfg.CustomResolutions = string.Join(",", savedResolutions);
                    }
                    _cfg.Resolution = v;
                    SaveConfigSilent();
                }
                else
                {
                    MessageBox.Show("Invalid resolution '" + v + "'.\nUse even dimensions WxH between 640x360 and 7680x4320 (e.g. 1366x768).", "Daru \u2014 Resolution", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    _loadingUi = true; _qRes.SelectedValue = _cfg.Resolution; _loadingUi = false;
                }
            };
            _qFps.SelectedChanged += (s, e) => { if (!_loadingUi) { _cfg.FpsCap = _qFps.SelectedValue; SaveConfigSilent(); } };
            _qConsole.SelectedChanged += (s, e) =>
            {
                if (_loadingUi) return;
                _cfg.Console = string.Equals(_qConsole.SelectedValue, "Series X", StringComparison.OrdinalIgnoreCase) ? "series-x" : "series-s";
                _loadingUi = true;
                if (_segConsole != null) _segConsole.SelectedValue = _cfg.Console;
                _loadingUi = false;
                RefreshGpuTileDesc();
                SaveConfigSilent();
                RefreshReadiness();
            };
            _qUpscaler.SelectedChanged += (s, e) => { if (!_loadingUi) { _cfg.Upscaler = _qUpscaler.SelectedValue; _segUpscaler.SelectedValue = _cfg.Upscaler; SaveConfigSilent(); RefreshReadiness(); } };
            _qScale.SelectedChanged += (s, e) => { if (!_loadingUi) { _cfg.UpscalerScale = _qScale.SelectedValue; _ddScale.SelectedValue = _cfg.UpscalerScale; RefreshGpuTileDesc(); SaveConfigSilent(); } };
            _qFg.SelectedChanged += (s, e) =>
            {
                if (_loadingUi) return;
                _cfg.FrameGen = _qFg.SelectedValue;
                NormalizeFgBackend();
                RefreshFgBackendItems();
                _loadingUi = true;
                _ddFgGen.SelectedValue = _cfg.FrameGen;
                _ddFgBackend.SelectedValue = _cfg.FrameGenerator;
                _qFgBackend.SelectedValue = _cfg.FrameGenerator;
                _loadingUi = false;
                SaveConfigSilent();
                RefreshReadiness();
                if (IsMultiFg(_cfg.FrameGen)) NotifyMissingFgDlls();
            };
            _qFgBackend.SelectedChanged += (s, e) =>
            {
                if (_loadingUi) return;
                bool selDlss = string.Equals(_qFgBackend.SelectedValue, "dlss", StringComparison.OrdinalIgnoreCase);
                if (selDlss && IsMultiFg(_cfg.FrameGen))
                    _cfg.FrameGenerator = "dlss-mfg";
                else
                    _cfg.FrameGenerator = _qFgBackend.SelectedValue;
                _loadingUi = true;
                _qFgBackend.SelectedValue = _cfg.FrameGenerator;
                _ddFgBackend.SelectedValue = _cfg.FrameGenerator;
                _loadingUi = false;
                SaveConfigSilent();
                RefreshReadiness();
                NotifyMissingFgDlls();
            };
            _qTex.SelectedChanged += (s, e) =>
            {
                if (_loadingUi) return;
                GameSettingsIni.SetSingleKey(GameSettingsIni.GetPath(_larpRoot), "texture_detail", _qTex.SelectedValue);
                LoadIniRows();
            };
            _qCrowd.SelectedChanged += (s, e) =>
            {
                if (_loadingUi) return;
                string v = _qCrowd.SelectedValue;
                GameSettingsIni.SetSingleKey(GameSettingsIni.GetPath(_larpRoot), "crowd_density", (v == "100%") ? "default" : v);
                LoadIniRows();
            };
            _qTraffic.SelectedChanged += (s, e) =>
            {
                if (_loadingUi) return;
                string v = _qTraffic.SelectedValue;
                GameSettingsIni.SetSingleKey(GameSettingsIni.GetPath(_larpRoot), "traffic_density", (v == "100%") ? "default" : v);
                LoadIniRows();
            };
            _qOpt4Gb.CheckedChanged += (s, e) => { if (!_loadingUi) ApplyVramToggle("4 GB", _qOpt4Gb.Checked); };
            _qOpt6Gb.CheckedChanged += (s, e) => { if (!_loadingUi) ApplyVramToggle("6 GB", _qOpt6Gb.Checked); };
            _qGtxMode.CheckedChanged += (s, e) => { if (!_loadingUi) ApplyGtxToggle(_qGtxMode.Checked); };
            _qRt.CheckedChanged += (s, e) => { if (!_loadingUi) ApplyRayTracingToggle(_qRt.Checked); };

            // New Daru Preset Deck: 4 GB / 6 GB pill + 4 preset cards + quick feature chips
            CardPanel presetBar = MakeCard(false, S(132));
            presetBar.Dock = DockStyle.Bottom;
            presetBar.Padding = new Padding(S(14), S(10), S(14), S(10));

            Panel tierHeader = new Panel { Dock = DockStyle.Top, Height = S(30), BackColor = _pal.BgElevated };
            Label lblPreset = new Label { Text = "Presets", UseMnemonic = false, Location = P(2, 5), AutoSize = true, Font = new Font("Segoe UI", 9.6f, FontStyle.Bold) };
            _titleLabels.Add(lblPreset);
            _segPresetTier = new SegmentedControl(new[] { "4 GB", "6 GB" }, _dpi) { Location = P(72, 1) };
            _segPresetTier.Width = S(128);
            _segPresetTier.SelectedValue = (EffectiveVramMode() == "6 GB") ? "6 GB" : "4 GB";
            _segPresetTier.SelectedChanged += (s, e) =>
            {
                if (_loadingUi) return;
                string t = _segPresetTier.SelectedValue == "6 GB" ? "6 GB" : "4 GB";
                string cur = string.IsNullOrEmpty(_cfg.PresetId) ? "720p-2x" : _cfg.PresetId;
                ApplyDaruPreset(cur, t, false);
            };
            _lblRamChip = new Label { Text = GetRamStatusChip(), Location = P(214, 6), Size = Z(280, 18), AutoEllipsis = true, Font = new Font("Segoe UI", 7.8f, FontStyle.Bold) };
            _btnUpgradeApply720 = new AccentButton("Apply 720p 2x") { Size = Z(112, 24), Location = P(520, 2), Visible = !string.Equals(_cfg.ConfigVersion, AppVersion, StringComparison.OrdinalIgnoreCase) };
            _btnUpgradeApply720.Click += (s, e) =>
            {
                _cfg.ConfigVersion = AppVersion;
                string t = (EffectiveVramMode() == "6 GB") ? "6 GB" : "4 GB";
                ApplyDaruPreset("720p-2x", t, true);
                _btnUpgradeApply720.Visible = false;
            };
            tierHeader.Controls.AddRange(new Control[] { lblPreset, _segPresetTier, _lblRamChip, _btnUpgradeApply720 });
            tierHeader.Resize += (s, e) =>
            {
                _btnUpgradeApply720.Left = tierHeader.ClientSize.Width - _btnUpgradeApply720.Width - S(2);
                _lblRamChip.Width = Math.Max(S(100), _btnUpgradeApply720.Left - _lblRamChip.Left - S(10));
            };

            TableLayoutPanel cardRow = new TableLayoutPanel { Dock = DockStyle.Top, Height = S(52), ColumnCount = 4, RowCount = 1, BackColor = _pal.BgElevated, Padding = new Padding(0, S(4), 0, S(4)) };
            for (int i = 0; i < 4; i++) cardRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
            _presetCards.Clear();
            foreach (var pSpec in DaruPresets)
            {
                DaruPresetSpec cap = pSpec;
                Panel card = new Panel { Dock = DockStyle.Fill, Margin = new Padding(S(3), 0, S(3), 0), Cursor = Cursors.Hand, Tag = cap.Id };
                card.Paint += (s, e) =>
                {
                    bool sel = string.Equals(_cfg.PresetId, cap.Id, StringComparison.OrdinalIgnoreCase);
                    Color bg = sel ? Color.FromArgb(42, 34, 22) : _pal.Surface;
                    Color br = sel ? _pal.Accent : _pal.Border;
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    RectangleF rf = new RectangleF(0.5f, 0.5f, card.Width - 1f, card.Height - 1f);
                    using (SolidBrush sb = new SolidBrush(_pal.IsDark ? bg : (sel ? Color.FromArgb(255, 243, 220) : _pal.Surface))) Gfx.FillRound(e.Graphics, sb, rf, 6f * _dpi);
                    using (Pen pen = new Pen(br, sel ? 1.8f : 1f)) Gfx.DrawRound(e.Graphics, pen, rf, 6f * _dpi);
                    using (Font ft = new Font("Segoe UI", 9.6f, FontStyle.Bold))
                    using (SolidBrush tb = new SolidBrush(_pal.Fg))
                        e.Graphics.DrawString(cap.Title, ft, tb, S(10), S(7));
                    using (Font fb = new Font("Segoe UI", 6.8f, FontStyle.Bold))
                    using (SolidBrush bb = new SolidBrush(cap.Experimental ? _pal.Warn : _pal.Accent))
                        e.Graphics.DrawString(cap.Badge, fb, bb, card.Width - S(58), S(9));
                    using (Font fs = new Font("Segoe UI", 7.4f))
                    using (SolidBrush sb2 = new SolidBrush(_pal.FgMuted))
                        e.Graphics.DrawString(cap.Res + " \u00B7 DLSS " + cap.Scale + " \u00B7 FG " + cap.FrameGen, fs, sb2, S(10), S(26));
                };
                card.Click += (s, e) =>
                {
                    string t = (_segPresetTier != null && _segPresetTier.SelectedValue == "6 GB") ? "6 GB" : "4 GB";
                    ApplyDaruPreset(cap.Id, t, false);
                };
                _presetCards[cap.Id] = card;
                cardRow.Controls.Add(card);
            }

            FlowLayoutPanel chipRow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, BackColor = _pal.BgElevated, Padding = new Padding(0, S(3), 0, 0) };
            _btnChipRain = new AccentButton("Rain Fix: ON") { Size = Z(116, 26), Margin = new Padding(S(2), 0, S(6), 0) };
            _btnChipRain.Click += (s, e) => { _cfg.RainFix = !_cfg.RainFix; SaveConfigSilent(); RefreshQuickChips(); };
            _btnChipSm86 = new AccentButton("SM86: OFF") { Size = Z(148, 26), Margin = new Padding(0, 0, S(6), 0) };
            _btnChipSm86.Click += (s, e) => OnSm86ChipClicked();
            _btnChipLowLat = new AccentButton("Low-Lat FG: OFF") { Size = Z(128, 26), Margin = new Padding(0, 0, S(6), 0) };
            _btnChipLowLat.Click += (s, e) => { _cfg.LowLatencyFg = !_cfg.LowLatencyFg; SaveConfigSilent(); RefreshQuickChips(); };
            _btnChipBackup = new AccentButton("Auto Backup: ON") { Size = Z(134, 26), Margin = new Padding(0, 0, S(6), 0) };
            _btnChipBackup.Click += (s, e) => { _cfg.AutoSaveBackup = !_cfg.AutoSaveBackup; SaveConfigSilent(); RefreshQuickChips(); };
            chipRow.Controls.AddRange(new Control[] { _btnChipRain, _btnChipLowLat, _btnChipBackup });
            Label lblPresetOrigin = new Label { Text = "\u00B7  Tuned from AMER v6.0.1 / TEST2", AutoSize = true, Margin = new Padding(S(8), S(6), 0, 0), Font = new Font("Segoe UI", 7.8f) };
            _mutedLabels.Add(lblPresetOrigin);
            chipRow.Controls.Add(lblPresetOrigin);
            RefreshQuickChips();

            presetBar.Controls.Add(chipRow);
            presetBar.Controls.Add(cardRow);
            presetBar.Controls.Add(tierHeader);

            _pagePlay.Controls.Add(studioDeck);
            _pagePlay.Controls.Add(MakeSpacer(S(8)));
            _pagePlay.Controls.Add(presetBar);
            _pagePlay.Controls.Add(MakeSpacer(S(10)));
            _pagePlay.Controls.Add(_cardHero);
        }

        // ====================================================================
        // Page: MODS (Reuses apps/larp/src/mods.rs + LARP_MODS_DISABLED)
        // ====================================================================
        private void BuildModsPage()
        {
            _pageMods = new Panel { Dock = DockStyle.Fill, Visible = false };
            CardPanel hdr = MakeCard(true, S(78));
            hdr.Dock = DockStyle.Top;
            Label lbl = new Label { Text = "Mods Manager", Location = P(20, 14), AutoSize = true, Font = new Font("Segoe UI", 13.0f, FontStyle.Bold) };
            _titleLabels.Add(lbl);
            _lblModsSummary = new Label { Text = "Loads .dll / .asi from mods\\ (powered by LARP_MODS_DISABLED).", Location = P(20, 42), Size = Z(420, 18), Font = new Font("Segoe UI", 8.2f) };
            _mutedLabels.Add(_lblModsSummary);
            AccentButton bAdd = new AccentButton("Add Mod...", true) { Size = Z(104, 30), Location = P(500, 24) };
            bAdd.Click += (s, e) => AddModFileDialog();
            AccentButton bOpen = new AccentButton("Open Folder") { Size = Z(104, 30), Location = P(612, 24) };
            bOpen.Click += (s, e) => { string d = Path.Combine(_larpRoot, "mods"); Directory.CreateDirectory(d); try { Process.Start(d); } catch { } };
            AccentButton bDisAll = new AccentButton("Disable All") { Size = Z(96, 30), Location = P(724, 24) };
            bDisAll.Click += (s, e) => DisableAllMods();
            AccentButton bRef = new AccentButton("Refresh") { Size = Z(78, 30), Location = P(828, 24) };
            bRef.Click += (s, e) => RefreshModsList();
            hdr.Controls.AddRange(new Control[] { lbl, _lblModsSummary, bAdd, bOpen, bDisAll, bRef });
            hdr.Resize += (s, e) =>
            {
                int r = hdr.ClientSize.Width - S(16);
                bRef.Left = r - bRef.Width;
                bDisAll.Left = bRef.Left - bDisAll.Width - S(8);
                bOpen.Left = bDisAll.Left - bOpen.Width - S(8);
                bAdd.Left = bOpen.Left - bAdd.Width - S(8);
                _lblModsSummary.Width = Math.Max(S(160), bAdd.Left - S(28));
            };

            CardPanel listCard = MakeCard(false, S(360));
            listCard.Dock = DockStyle.Fill;
            listCard.Padding = new Padding(S(12));
            _modsListPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = _pal.BgElevated };
            listCard.Controls.Add(_modsListPanel);

            _pageMods.Controls.Add(listCard);
            _pageMods.Controls.Add(MakeSpacer(S(12)));
            _pageMods.Controls.Add(hdr);
        }

        // ====================================================================
        // Page 2: PC SETUP (Dedicated System Readiness, Runtimes & Maintenance)
        // ====================================================================
        private void BuildSetupPage()
        {
            _pageSetup = new Panel { Dock = DockStyle.Fill, Visible = false };

            CardPanel topCard = MakeCard(true, S(84));
            topCard.Dock = DockStyle.Top;
            Label lblTitle = new Label { Text = "PC Setup & Readiness", UseMnemonic = false, Location = P(20, 14), AutoSize = true, Font = new Font("Segoe UI", 12.0f, FontStyle.Bold) };
            _titleLabels.Add(lblTitle);
            _lblSetupSummary = new Label { Text = "Checking system configuration...", Location = P(20, 42), Size = Z(520, 22), AutoEllipsis = true, Font = new Font("Segoe UI", 8.6f) };
            _mutedLabels.Add(_lblSetupSummary);
            _btnFixAllSetup = new AccentButton("Fix Recommended", true) { Location = P(510, 24), Size = Z(154, 34) };
            _btnFixAllSetup.Click += (s, e) => FixAllRecommendedSetup();
            AccentButton bSetup4Gb = new AccentButton("4 GB Preset") { Location = P(310, 24), Size = Z(94, 34) };
            AccentButton bSetup6Gb = new AccentButton("6 GB Preset") { Location = P(410, 24), Size = Z(94, 34) };
            bSetup4Gb.Click += (s, e) => ApplyVramPresetWithSummary("4 GB");
            bSetup6Gb.Click += (s, e) => ApplyVramPresetWithSummary("6 GB");
            topCard.Controls.AddRange(new Control[] { lblTitle, _lblSetupSummary, bSetup4Gb, bSetup6Gb, _btnFixAllSetup });
            topCard.Resize += (s, e) =>
            {
                _btnFixAllSetup.Left = Math.Max(S(460), topCard.ClientSize.Width - _btnFixAllSetup.Width - S(18));
                bSetup6Gb.Left = _btnFixAllSetup.Left - bSetup6Gb.Width - S(6);
                bSetup4Gb.Left = bSetup6Gb.Left - bSetup4Gb.Width - S(6);
                _lblSetupSummary.Width = Math.Max(S(200), bSetup4Gb.Left - S(26));
            };

            CardPanel listCard = MakeCard(false, S(380));
            listCard.Dock = DockStyle.Fill;
            listCard.Padding = new Padding(S(4));
            FlowLayoutPanel flp = MakeRowsHost(listCard);

            Panel folderBox = new Panel { Size = Z(290, 30), BackColor = Color.Transparent };
            _lblGameDirVal = new Label { Text = _gameDir, Location = P(0, 6), Size = Z(194, 20), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.2f) };
            _mutedLabels.Add(_lblGameDirVal);
            AccentButton bBrowse = new AccentButton("Browse...") { Location = P(202, 0), Size = Z(88, 30) };
            bBrowse.Click += (s, e) => BrowseGameFolder();
            folderBox.Controls.AddRange(new Control[] { _lblGameDirVal, bBrowse });

            Panel rtBox = new Panel { Size = Z(420, 30), BackColor = Color.Transparent };
            _lblUpscalerRuntimeState = new Label { Text = "", Location = P(0, 6), Size = Z(140, 18), TextAlign = ContentAlignment.MiddleRight, AutoEllipsis = true, Font = new Font("Segoe UI", 8.0f) };
            _mutedLabels.Add(_lblUpscalerRuntimeState);
            _btnDlDlss = new AccentButton("DLSS") { Location = P(148, 0), Size = Z(86, 30) };
            _btnDlFsr = new AccentButton("FSR") { Location = P(240, 0), Size = Z(82, 30) };
            _btnDlXess = new AccentButton("XeSS") { Location = P(328, 0), Size = Z(92, 30) };
            _btnDlDlss.Click += (s, e) => PromptAndDownloadDlss();
            _btnDlFsr.Click += (s, e) => StartRuntimeDownload(false, false, true, false);
            _btnDlXess.Click += (s, e) => StartRuntimeDownload(false, false, false, true);
            rtBox.Controls.AddRange(new Control[] { _lblUpscalerRuntimeState, _btnDlDlss, _btnDlFsr, _btnDlXess });

            Panel reflexDlBox = new Panel { Size = Z(290, 30), BackColor = Color.Transparent };
            _btnDlReflex = new AccentButton("Download Reflex") { Location = P(32, 0), Size = Z(130, 30) };
            _btnDlReflex2 = new AccentButton("Reflex 2...") { Location = P(168, 0), Size = Z(122, 30) };
            _btnDlReflex.Click += (s, e) => StartRuntimeDownload(false, true, false, false, false);
            _btnDlReflex2.Click += (s, e) => ImportOrExplainReflex2();
            reflexDlBox.Controls.AddRange(new Control[] { _btnDlReflex, _btnDlReflex2 });

            Panel mfgBox = new Panel { Size = Z(290, 30), BackColor = Color.Transparent };
            _lblMfgVal = new Label { Text = "Checking...", Location = P(0, 6), Size = Z(134, 20), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.2f) };
            _mutedLabels.Add(_lblMfgVal);
            _btnDlMfg = new AccentButton("Download MFG") { Location = P(142, 0), Size = Z(148, 30) };
            _btnDlMfg.Click += (s, e) => StartRuntimeDownload(!HasDlssCore(), !HasDlssFg() || !HasStreamline(), false, false, true);
            mfgBox.Controls.AddRange(new Control[] { _lblMfgVal, _btnDlMfg });

            Panel gpuBox = new Panel { Size = Z(290, 30), BackColor = Color.Transparent };
            _lblGpuPrefVal = new Label { Text = "Checking...", Location = P(0, 6), Size = Z(134, 20), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.2f) };
            _mutedLabels.Add(_lblGpuPrefVal);
            AccentButton bGpuPref = new AccentButton("Set High-Perf GPU") { Location = P(142, 0), Size = Z(148, 30) };
            bGpuPref.Click += (s, e) => ApplyWindowsHighPerfGpuPref();
            gpuBox.Controls.AddRange(new Control[] { _lblGpuPrefVal, bGpuPref });

            Panel nvHeapBox = new Panel { Size = Z(290, 30), BackColor = Color.Transparent };
            _lblNvHeapVal = new Label { Text = "Checking...", Location = P(0, 6), Size = Z(134, 20), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.2f) };
            _mutedLabels.Add(_lblNvHeapVal);
            _btnNvHeap = new AccentButton("Set Shader Heap") { Location = P(142, 0), Size = Z(148, 30) };
            _btnNvHeap.Click += (s, e) => ApplyNvShaderHeap();
            nvHeapBox.Controls.AddRange(new Control[] { _lblNvHeapVal, _btnNvHeap });

            Panel pagefileBox = new Panel { Size = Z(360, 30), BackColor = Color.Transparent };
            _lblPagefileVal = new Label { Text = "Checking...", Location = P(0, 6), Size = Z(134, 20), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.2f) };
            _mutedLabels.Add(_lblPagefileVal);
            AccentButton bPagefileGuide = new AccentButton("Guide") { Location = P(142, 0), Size = Z(64, 30) };
            bPagefileGuide.Click += (s, e) => ShowPagefileGuide();
            _btnPagefile = new AccentButton("Fix Pagefile") { Location = P(212, 0), Size = Z(148, 30) };
            _btnPagefile.Click += (s, e) => ApplyPagefileFix();
            pagefileBox.Controls.AddRange(new Control[] { _lblPagefileVal, bPagefileGuide, _btnPagefile });

            Panel diskBox = new Panel { Size = Z(290, 30), BackColor = Color.Transparent };
            _lblDiskVal = new Label { Text = "Checking...", Location = P(0, 6), Size = Z(194, 20), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.2f) };
            _mutedLabels.Add(_lblDiskVal);
            AccentButton bOpenRoot = new AccentButton("Open Folder") { Location = P(202, 0), Size = Z(88, 30) };
            bOpenRoot.Click += (s, e) => { try { Process.Start("explorer.exe", _larpRoot); } catch { } };
            diskBox.Controls.AddRange(new Control[] { _lblDiskVal, bOpenRoot });

            Panel savesBox = new Panel { Size = Z(360, 30), BackColor = Color.Transparent };
            _lblSavesVal = new Label { Text = "", Location = P(0, 6), Size = Z(134, 20), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.2f) };
            _mutedLabels.Add(_lblSavesVal);
            AccentButton bSavesGuide = new AccentButton("Guide") { Location = P(142, 0), Size = Z(64, 30) };
            bSavesGuide.Click += (s, e) => ShowSaveImportGuide();
            AccentButton bBackupNow = new AccentButton("Backup") { Location = P(210, 0), Size = Z(64, 30) };
            bBackupNow.Click += (s, e) => { string p = RunAutoSaveBackup(true); MessageBox.Show(p != null ? "Save backup created:\n" + p : "No save files found yet.", "Daru \u2014 Save Backup", MessageBoxButtons.OK, MessageBoxIcon.Information); };
            AccentButton bImportSaves = new AccentButton("Import Saves...") { Location = P(278, 0), Size = Z(112, 30) };
            bImportSaves.Click += (s, e) => ImportSavesFromFolder();
            savesBox.Size = Z(392, 30);
            savesBox.Controls.AddRange(new Control[] { _lblSavesVal, bSavesGuide, bBackupNow, bImportSaves });

            Panel cacheBox = new Panel { Size = Z(290, 30), BackColor = Color.Transparent };
            _lblCacheVal = new Label { Text = "", Location = P(0, 6), Size = Z(134, 20), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.2f) };
            _mutedLabels.Add(_lblCacheVal);
            AccentButton bClearCache = new AccentButton("Clear Cache") { Location = P(142, 0), Size = Z(148, 30) };
            bClearCache.Click += (s, e) => { ClearCompiledShaderCache(); RefreshReadiness(); };
            cacheBox.Controls.AddRange(new Control[] { _lblCacheVal, bClearCache });

            Panel updateBox = new Panel { Size = Z(424, 30), BackColor = Color.Transparent };
            _lblAdvUpdateVal = new Label { Text = "Local v" + AppVersion, Location = P(0, 6), Size = Z(120, 20), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.2f) };
            _mutedLabels.Add(_lblAdvUpdateVal);
            _chkPrerelease = new ToggleSwitch(_dpi) { Checked = _cfg.IncludePrereleases, Location = P(126, 4) };
            _chkPrerelease.CheckedChanged += (s, e) => { if (!_loadingUi) { _cfg.IncludePrereleases = _chkPrerelease.Checked; SaveConfigSilent(); } };
            Label lblPre = new Label { Text = "Pre", Location = P(174, 6), Size = Z(28, 18), Font = new Font("Segoe UI", 7.8f) };
            _mutedLabels.Add(lblPre);
            _btnAdvCheckUpdate = new AccentButton("Check") { Location = P(206, 0), Size = Z(98, 30) };
            _btnAdvCheckUpdate.Click += (s, e) => OnCheckUpdateClicked();
            _btnRollbackUpdate = new AccentButton("Rollback") { Location = P(310, 0), Size = Z(104, 30), Enabled = !string.IsNullOrEmpty(_cfg.LastUpdateBackupDir) && Directory.Exists(_cfg.LastUpdateBackupDir) };
            _btnRollbackUpdate.Click += (s, e) => RollbackLastUpdate();
            updateBox.Controls.AddRange(new Control[] { _lblAdvUpdateVal, _chkPrerelease, lblPre, _btnAdvCheckUpdate, _btnRollbackUpdate });

            AddRow(flp, "Game Directory", "Folder containing game_scarlett_master.exe.", folderBox);
            AddRow(flp, "Upscalers (DLSS / FSR / XeSS)", "SHA-256 verified upscaling DLLs installed into bin\\.", rtBox);
            AddRow(flp, "Low Latency (Reflex / Reflex 2)", "Download official NVIDIA Reflex (Streamline) or import nvngx_latewarp.dll for Reflex 2.", reflexDlBox);
            if (_gpu.IsNvidia && NeedsExternalMfg()) AddRow(flp, "MFG Unlocker (RTX 30/20)", "SHA-256 verified Universal MFG Unlocker (bin\\mfg\\winmm.dll).", mfgBox);
            AddRow(flp, "Windows GPU Preference", "Force discrete GPU (High Performance) for Daru.", gpuBox);
            if (_gpu.IsNvidia) AddRow(flp, "NVIDIA Shader Heap", "Raise driver shader heap (1024+ MiB) to prevent 0x887A0005 crashes.", nvHeapBox);
            AccentButton compileThreads = new AccentButton("Compile Threads...") { Size = Z(148, 30) };
            compileThreads.Click += (s, e) => ConfigureCompileThreads();
            AddRow(flp, "Shader Compile Threads", "Auto uses the memory-aware limit. More threads may use more RAM.", compileThreads);
            AddRow(flp, "Windows Pagefile", "Custom 50000-60000 MB (50-60 GB) on your largest SSD recommended. Click Guide for manual steps.", pagefileBox);
            AddRow(flp, "Drive Space (Cache)", "Free space on Daru's drive for rolling streaming cache (>= 10 GB recommended).", diskBox);
            AddRow(flp, "Import Saves (AMER / VODKA)", "Copy saves from AMER, VODKA, or larp folder (auto-backups current saves). Click Guide for paths.", savesBox);
            AddRow(flp, "Shader Cache", "Clear Daru's compiled shader cache if needed (keeps saves & settings). Always compile shaders fresh here.", cacheBox);
            AddRow(flp, "Daru Updates", "Check devadobe11-pixel/daru-launcher releases for updates (keeps saves & settings).", updateBox);

            _pageSetup.Controls.Add(listCard);
            _pageSetup.Controls.Add(MakeSpacer(S(14)));
            _pageSetup.Controls.Add(topCard);
        }

        // ====================================================================
        // Page 3: SETTINGS (4 Focused Tabs + Instant Auto-Save)
        // ====================================================================
        private void BuildSettingsPage()
        {
            _pageSettings = new Panel { Dock = DockStyle.Fill, Visible = false };

            Panel subBar = new Panel { Dock = DockStyle.Top, Height = S(42) };
            _subBtnUp = new AccentButton("Display & Upscaling") { Location = P(0, 4), Size = Z(148, 32) };
            _subBtnGfx = new AccentButton("Graphics") { Location = P(156, 4), Size = Z(98, 32) };
            _subBtnCtrl = new AccentButton("Controls") { Location = P(262, 4), Size = Z(96, 32) };
            _subBtnAdv = new AccentButton("Engine INI") { Location = P(366, 4), Size = Z(104, 32) };

            _lblAutoSaved = new Label { Text = "\u25CF  Auto-saved", Tag = "status_ok", Location = P(560, 11), Size = Z(110, 20), TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.2f) };
            subBar.Resize += (s, e) => { _lblAutoSaved.Left = Math.Max(S(480), subBar.ClientSize.Width - _lblAutoSaved.Width); };

            _subBtnUp.Click += (s, e) => SwitchSettingsSub("up");
            _subBtnGfx.Click += (s, e) => { LoadIniRows(); SwitchSettingsSub("gfx"); };
            _subBtnCtrl.Click += (s, e) => SwitchSettingsSub("ctrl");
            _subBtnAdv.Click += (s, e) => { EnsureAdvancedBuilt(); LoadIniRows(); SwitchSettingsSub("adv"); };

            subBar.Controls.AddRange(new Control[] { _subBtnUp, _subBtnGfx, _subBtnCtrl, _subBtnAdv, _lblAutoSaved });

            Panel host = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, S(8), 0, 0) };
            BuildSubUpscaling();
            BuildSubGraphics();
            BuildSubControls();
            BuildSubAdvanced();

            host.Controls.AddRange(new Control[] { _subUp, _subGfx, _subCtrl, _subAdv });
            _pageSettings.Controls.Add(host);
            _pageSettings.Controls.Add(subBar);
        }

        private void BuildSubGraphics()
        {
            _subGfx = new Panel { Dock = DockStyle.Fill, Visible = false };
            CardPanel card = MakeCard(false, S(440));
            card.Dock = DockStyle.Fill;
            card.Padding = new Padding(S(4));
            _gfxListHost = MakeRowsHost(card);
            foreach (SettingDef def in SettingsCatalog.MainGraphicsDefs)
            {
                SettingRowPanel row = CreateAutoSaveIniRow(def);
                _iniRows.Add(row);
                _gfxListHost.Controls.Add(row);
            }
            _subGfx.Controls.Add(card);
        }

        private void BuildSubUpscaling()
        {
            _subUp = new Panel { Dock = DockStyle.Fill };
            CardPanel card = MakeCard(false, S(440));
            card.Dock = DockStyle.Fill;
            card.Padding = new Padding(S(4));
            FlowLayoutPanel flp = MakeRowsHost(card);

            _ddGpuMode = new ModernDropdown(new[] { "Auto", "Standard (RTX / RX 6000+)", "No-RT (GTX 16xx)", "Legacy (GTX 10xx)" }, _dpi, 224);
            _segUpscaler = new SegmentedControl(new[] { "dlss", "fsr", "xess", "dittosr", "off" }, _dpi);
            _ddScale = new ModernDropdown(new[] { "0.333", "0.40", "0.50", "0.5333", "0.58", "0.667", "0.77", "1.00" }, _dpi, 155, true);
            _ddDlssPreset = new ModernDropdown(new[] { "M", "K", "L", "J", "E", "Default" }, _dpi, 140);
            _ddFgGen = new ModernDropdown(new[] { "off", "2x", "3x", "4x", "5x", "6x" }, _dpi, 140);
            _ddFgBackend = new ModernDropdown(new[] { "Auto", "dlss", "dlss-mfg", "mvfg", "fsr", "xess", "ditto" }, _dpi, 155);
            _segReflex = new SegmentedControl(new[] { "Auto", "off", "on", "boost" }, _dpi);
            _tgReflex2 = new ToggleSwitch(_dpi);
            _tgDlssRr = new ToggleSwitch(_dpi);
            _ddRrPreset = new ModernDropdown(new[] { "F", "E", "D" }, _dpi, 110);
            _ddSharpening = new ModernDropdown(new[] { "off", "0.1", "0.2", "0.3", "0.4", "0.5", "0.6", "0.7", "0.8", "0.9", "1.0" }, _dpi, 140);

            _segConsole = new SegmentedControl(new[] { "series-s", "series-x" }, _dpi);
            _segDisplayMode = new SegmentedControl(new[] { "borderless", "fullscreen", "windowed" }, _dpi);
            _segForceAf = new SegmentedControl(new[] { "16", "8", "4", "0" }, _dpi);
            _segAfterLaunch = new SegmentedControl(new[] { "minimize", "close", "keep" }, _dpi);
            _ddStreamBudget = new ModernDropdown(new[] { "Auto", "2048", "2560", "3072", "3584", "4096" }, _dpi, 140, true);
            _tgOpt4Gb = new ToggleSwitch(_dpi);
            _tgOpt6Gb = new ToggleSwitch(_dpi);
            _tgRt = new ToggleSwitch(_dpi);
            _tgSkipIntro = new ToggleSwitch(_dpi);
            _tgHdr = new ToggleSwitch(_dpi);
            _tgForce60 = new ToggleSwitch(_dpi);
            _tgNoTearing = new ToggleSwitch(_dpi);
            _tgTrainer = new ToggleSwitch(_dpi);
            _tgStrictAlias = new ToggleSwitch(_dpi);

            AddRow(flp, "GPU Mode", "Auto always uses default bin\\larp.exe. Pick No-RT / Legacy or use the GTX tab for larp-legacy.exe.", _ddGpuMode);
            AddRow(flp, "Ray Tracing", "ON: full DXR 1.1 ray tracing. OFF: No-RT mode (higher FPS, lighter lighting/reflection fidelity).", _tgRt);
            AddRow(flp, "Upscaler", "NVIDIA DLSS, AMD FSR, Intel XeSS, DittoSR, or Off.", _segUpscaler);
            AddRow(flp, "Render Scale", "0.50 Performance, 0.58 Balanced, 0.667 Quality, 1.00 Native.", _ddScale);
            AddRow(flp, "DLSS Preset", "DLSS model preset (M for RTX 40/50, E recommended on RTX 20/30).", _ddDlssPreset);
            AddRow(flp, "Frame Generation", "2x = standard FG, 3x-6x = Multi-Frame Gen (MVFG, DLSS MFG, or XeSS MFG Unlocker).", _ddFgGen);
            _upFgBackendRow = new SettingRowPanel("", "", "Frame Generator", "Auto: 2x=DLSS (RTX 40/50), 3x-6x=MVFG (any GPU), FSR elsewhere. dlss, dlss-mfg & xess (2x-6x) are unlocked for manual selection.", _dpi) { Width = S(680), Pal = _pal };
            _upFgBackendRow.AttachControl(_ddFgBackend);
            flp.Controls.Add(_upFgBackendRow);
            AddRow(flp, "NVIDIA Reflex", "Standard low-latency mode (download via Setup -> Reflex). Auto = ON with Frame Gen.", _segReflex);
            AddRow(flp, "NVIDIA Reflex 2 (Latewarp)", "Requires nvngx_latewarp.dll in bin\\streamline\\ + future larp.exe Frame Warp support (AMER #52 / #38).", _tgReflex2);
            AddRow(flp, "DLSS Ray Reconstruction (Opt-in)", "Default OFF. Uses bin\\dlss\\nvngx_dlssd.dll (~46 MiB, Setup -> DLSS). Falls back to DLSS SR if missing.", _tgDlssRr);
            AddRow(flp, "DLSS RR Preset", "Ray Reconstruction model preset (F default, E, or D).", _ddRrPreset);
            AddRow(flp, "Sharpening", "Post-upscale sharpening strength.", _ddSharpening);

            AddRow(flp, "4 GB VRAM Preset (Tuned)", "ON: 720p + Series S + scale 0.50 + DLSS L + XeSS 2x + REFLEX_WITH_XEFG + 1 level down tex + low RT/water.", _tgOpt4Gb);
            AddRow(flp, "6 GB VRAM Preset (Tuned)", "ON: 720p + Series S + scale <=0.667 + DLSS K + XeSS 2x + full tex + Tier-A + half-res UI.", _tgOpt6Gb);
            AddRow(flp, "Console Profile", "Emulated console target (Series S recommended on 4 / 6 GB VRAM).", _segConsole);
            AddRow(flp, "Display Mode", "Borderless, fullscreen, or windowed.", _segDisplayMode);
            AddRow(flp, "Anisotropic Filtering", "Texture sharpness at oblique angles (0 = default).", _segForceAf);
            AddRow(flp, "HDR Output", "Enable HDR10 on HDR displays.", _tgHdr);
            AddRow(flp, "Temporary 60 Hz", "Switch high-Hz display to 60 Hz while playing, auto-restore on exit.", _tgForce60);
            AddRow(flp, "No Tearing (VSync)", "Disable DXGI tearing (LARP_NO_TEARING=1); eliminates mid-screen tear on 60 Hz.", _tgNoTearing);
            AddRow(flp, "Skip Intro Video", "Boot straight to the title screen.", _tgSkipIntro);
            AddRow(flp, "On Launch", "What Daru does after launching the game.", _segAfterLaunch);
            AddRow(flp, "In-Game Trainer", "Enable trainer menu in F10 overlay.", _tgTrainer);
            AddRow(flp, "Stream Budget (MB)", "Streaming memory limit (Auto adapts dynamically).", _ddStreamBudget);
            AddRow(flp, "Water Halo Alias Fix", "Strict tiled memory aliasing for beach/water artifacts (uses more VRAM).", _tgStrictAlias);

            EventHandler sync = (s, e) =>
            {
                if (_loadingUi) return;
                _cfg.Upscaler = _segUpscaler.SelectedValue;
                _cfg.UpscalerScale = _ddScale.SelectedValue;
                _cfg.DlssPreset = _ddDlssPreset.SelectedValue;
                _cfg.FrameGen = _ddFgGen.SelectedValue;
                bool selDlss = string.Equals(_ddFgBackend.SelectedValue, "dlss", StringComparison.OrdinalIgnoreCase);
                _cfg.FrameGenerator = (selDlss && IsMultiFg(_cfg.FrameGen)) ? "dlss-mfg" : _ddFgBackend.SelectedValue;
                RefreshFgBackendItems();

                _cfg.Console = _segConsole.SelectedValue;
                _cfg.DisplayMode = _segDisplayMode.SelectedValue;
                _cfg.ForceAf = _segForceAf.SelectedValue;
                _cfg.AfterLaunch = _segAfterLaunch.SelectedValue;
                _cfg.StreamBudget = _ddStreamBudget.SelectedValue;
                _cfg.SkipIntro = _tgSkipIntro.Checked;
                _cfg.HdrOutput = _tgHdr.Checked;
                _cfg.Force60Hz = _tgForce60.Checked;
                _cfg.NoTearing = _tgNoTearing.Checked;
                _cfg.Trainer = _tgTrainer.Checked;
                _cfg.StrictTiledAlias = _tgStrictAlias.Checked;
                _cfg.Reflex = _segReflex.SelectedValue;
                _cfg.Reflex2 = _tgReflex2.Checked;
                _cfg.DlssRr = _tgDlssRr.Checked;
                _cfg.DlssRrPreset = _ddRrPreset.SelectedValue;
                _cfg.Sharpening = _ddSharpening.SelectedValue;

                _loadingUi = true;
                _ddFgBackend.SelectedValue = _cfg.FrameGenerator;
                _qFgBackend.SelectedValue = _cfg.FrameGenerator;
                _qUpscaler.SelectedValue = _cfg.Upscaler;
                _qScale.SelectedValue = _cfg.UpscalerScale;
                _qFg.SelectedValue = _cfg.FrameGen;
                if (_qConsole != null) _qConsole.SelectedValue = string.Equals(_cfg.Console, "series-x", StringComparison.OrdinalIgnoreCase) ? "Series X" : "Series S";
                _loadingUi = false;
                RefreshGpuTileDesc();

                SaveConfigSilent();
                RefreshReadiness();
                if (s == _ddFgBackend || (s == _ddFgGen && IsMultiFg(_cfg.FrameGen))) NotifyMissingFgDlls();
            };
            _ddGpuMode.SelectedChanged += (s, e) => { if (!_loadingUi) ApplyGpuModeChange(_ddGpuMode.SelectedValue, true); };
            _segUpscaler.SelectedChanged += sync;
            _ddScale.SelectedChanged += sync;
            _ddDlssPreset.SelectedChanged += sync;
            _ddFgGen.SelectedChanged += sync;
            _ddFgBackend.SelectedChanged += sync;
            _segReflex.SelectedChanged += sync;
            _tgReflex2.CheckedChanged += (s, e) =>
            {
                if (_loadingUi) return;
                if (_tgReflex2.Checked && !File.Exists(Path.Combine(_larpRoot, @"bin\streamline\nvngx_latewarp.dll")))
                {
                    MessageBox.Show(
                        "bin\\streamline\\nvngx_latewarp.dll is not installed yet.\n\n" +
                        "NVIDIA does not publicly redistribute Reflex 2 (Frame Warp) on GitHub.\n" +
                        "Use Setup -> 'Reflex 2...' to import nvngx_latewarp.dll from a supported game (e.g., THE FINALS).\n" +
                        "Note: larp.exe also needs Latewarp hooks before Frame Warp activates (AMER issues #52 / #38).",
                        "Daru — Reflex 2 (Experimental)",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
                sync(s, e);
            };
            _ddSharpening.SelectedChanged += sync;
            _tgDlssRr.CheckedChanged += (s, e) =>
            {
                if (_loadingUi) return;
                if (_tgDlssRr.Checked && !File.Exists(Path.Combine(_larpRoot, @"bin\dlss\nvngx_dlssd.dll")))
                {
                    DialogResult dl = MessageBox.Show(
                        "DLSS Ray Reconstruction needs bin\\dlss\\nvngx_dlssd.dll (~46 MiB, optional).\n\n" +
                        "Download it now via Setup -> DLSS? (Already-verified DLSS files are skipped.)",
                        "Daru \u2014 DLSS Ray Reconstruction", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                    if (dl == DialogResult.Yes) { PromptAndDownloadDlss(); }
                }
                sync(s, e);
            };
            _ddRrPreset.SelectedChanged += sync;
            _tgOpt4Gb.CheckedChanged += (s, e) => { if (!_loadingUi) ApplyVramToggle("4 GB", _tgOpt4Gb.Checked); };
            _tgOpt6Gb.CheckedChanged += (s, e) => { if (!_loadingUi) ApplyVramToggle("6 GB", _tgOpt6Gb.Checked); };
            _tgRt.CheckedChanged += (s, e) => { if (!_loadingUi) ApplyRayTracingToggle(_tgRt.Checked); };
            _segConsole.SelectedChanged += sync;
            _segDisplayMode.SelectedChanged += sync;
            _segForceAf.SelectedChanged += sync;
            _segAfterLaunch.SelectedChanged += sync;
            _ddStreamBudget.SelectedChanged += sync;
            _tgSkipIntro.CheckedChanged += sync;
            _tgHdr.CheckedChanged += sync;
            _tgForce60.CheckedChanged += sync;
            _tgNoTearing.CheckedChanged += sync;
            _tgTrainer.CheckedChanged += sync;
            _tgStrictAlias.CheckedChanged += sync;

            _subUp.Controls.Add(card);
        }

        private void BuildSubControls()
        {
            _subCtrl = new Panel { Dock = DockStyle.Fill, Visible = false };
            CardPanel card = MakeCard(false, S(340));
            card.Dock = DockStyle.Fill;
            card.Padding = new Padding(S(4));
            FlowLayoutPanel flp = MakeRowsHost(card);

            _segPrompts = new SegmentedControl(new[] { "auto", "playstation", "xbox", "keys" }, _dpi);
            _segControlsMode = new SegmentedControl(new[] { "auto", "mnk", "pad" }, _dpi);
            _segMouseCamera = new SegmentedControl(new[] { "direct", "stick" }, _dpi);
            _segMapMouse = new SegmentedControl(new[] { "full", "wheel", "0" }, _dpi);
            _tgDualSense = new ToggleSwitch(_dpi);
            AccentButton btnIni = new AccentButton("Edit controls.ini") { Size = Z(142, 30) };
            btnIni.Click += (s, e) => OpenControlsIni();

            AddRow(flp, "Input Mode", "Pick mnk if mouse stops capturing (controller drift / Steam Input / virtual pads).", _segControlsMode);
            AddRow(flp, "Mouse Camera", "direct = 1:1 look. Switch to stick if mouse stutters or drops below 10 FPS.", _segMouseCamera);
            AddRow(flp, "World Map Mouse", "full = cursor/click/drag/zoom, wheel = zoom only, 0 = keyboard only.", _segMapMouse);
            AddRow(flp, "Button Prompts", "Controller or keyboard button icons shown in-game.", _segPrompts);
            AddRow(flp, "DualSense Triggers & Haptics", "PS5 DualSense adaptive triggers and vibration. While ON, SDL pads (Switch Pro, generic) are not read; Xbox and DualSense/DS4 still work.", _tgDualSense);
            AddRow(flp, "Keybindings & Sensitivity", "Open controls.ini to customize mouse & keyboard keys.", btnIni);

            _segPrompts.SelectedChanged += (s, e) => { if (!_loadingUi) { _cfg.Prompts = _segPrompts.SelectedValue; SaveConfigSilent(); } };
            _segControlsMode.SelectedChanged += (s, e) => { if (!_loadingUi) { _cfg.ControlsMode = _segControlsMode.SelectedValue; SaveConfigSilent(); } };
            _segMouseCamera.SelectedChanged += (s, e) => { if (!_loadingUi) { _cfg.MouseCamera = _segMouseCamera.SelectedValue; SaveConfigSilent(); } };
            _segMapMouse.SelectedChanged += (s, e) => { if (!_loadingUi) { _cfg.MapMouse = _segMapMouse.SelectedValue; SaveConfigSilent(); } };
            _tgDualSense.CheckedChanged += (s, e) => { if (!_loadingUi) { _cfg.DualSense = _tgDualSense.Checked; SaveConfigSilent(); } };

            _subCtrl.Controls.Add(card);
        }

        private void BuildSubAdvanced()
        {
            _subAdv = new Panel { Dock = DockStyle.Fill, Visible = false };

            Panel bar = new Panel { Dock = DockStyle.Top, Height = S(78) };
            _txtAdvSearch = new TextBox { Location = P(0, 4), Size = Z(310, 28), BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 9f) };
            _txtAdvSearch.HandleCreated += (s, e) => NativeApi.SetCueBanner(_txtAdvSearch, "Search engine settings...");
            _txtAdvSearch.TextChanged += (s, e) => FilterAdvanced();

            AccentButton bReset = new AccentButton("Reset Graphics") { Location = P(320, 2), Size = Z(108, 32) };
            AccentButton bRestore = new AccentButton("Restore Backup") { Location = P(434, 2), Size = Z(110, 32) };
            AccentButton bIni4Gb = new AccentButton("4 GB Preset") { Location = P(550, 2), Size = Z(86, 32) };
            AccentButton bIni936 = new AccentButton("936p Preset") { Location = P(642, 2), Size = Z(86, 32) };
            AccentButton bIni6Gb = new AccentButton("6 GB Preset") { Location = P(734, 2), Size = Z(86, 32) };
            bReset.Click += (s, e) => ResetAllIniDefaults();
            bRestore.Click += (s, e) => RestoreIniBackup();
            bIni4Gb.Click += (s, e) => ApplyVramPresetWithSummary("4 GB");
            bIni936.Click += (s, e) => ApplyVramPresetWithSummary("936p");
            bIni6Gb.Click += (s, e) => ApplyVramPresetWithSummary("6 GB");

            string[] cats = { "All", "Shadows", "Lighting", "World", "Textures", "Modified" };
            int cx = 0;
            foreach (string cat in cats)
            {
                string cap = cat;
                int bw = Math.Max(64, cat.Length * 7 + 22);
                AccentButton b = new AccentButton(cat) { Location = P(cx, 42), Size = Z(bw, 28), Primary = (cat == "All") };
                b.Click += (s, e) =>
                {
                    _advFilter = cap;
                    foreach (var kv in _advCatButtons) { kv.Value.Primary = (kv.Key == cap); kv.Value.Invalidate(); }
                    FilterAdvanced();
                };
                _advCatButtons[cat] = b;
                bar.Controls.Add(b);
                cx += bw + 6;
            }
            bar.Controls.AddRange(new Control[] { _txtAdvSearch, bReset, bRestore, bIni4Gb, bIni6Gb });

            CardPanel card = MakeCard(false, S(380));
            card.Dock = DockStyle.Fill;
            card.Padding = new Padding(S(4));
            _advListHost = MakeRowsHost(card);

            _subAdv.Controls.Add(card);
            _subAdv.Controls.Add(bar);
        }

        private void EnsureAdvancedBuilt()
        {
            if (_advancedBuilt) return;
            _advancedBuilt = true;
            _advListHost.SuspendLayout();

            foreach (SettingDef def in SettingsCatalog.AdvancedGraphicsDefs)
            {
                SettingRowPanel row = CreateAutoSaveIniRow(def);
                _iniRows.Add(row);
                _advListHost.Controls.Add(row);
            }

            _advListHost.ResumeLayout(true);
            ResizeFlowChildren(_advListHost);
            ApplyThemeRecursive(_advListHost);
        }

        private SettingRowPanel CreateAutoSaveIniRow(SettingDef def)
        {
            SettingRowPanel row = new SettingRowPanel(def.Key, def.Category, def.Label, def.About, _dpi) { Width = S(680), Pal = _pal };
            bool useSeg = def.Choices.Length <= 5 && def.Choices.Sum(c => c.Length) <= 34;

            Action<string> persist = (val) =>
            {
                if (_loadingUi) return;
                GameSettingsIni.SetSingleKey(GameSettingsIni.GetPath(_larpRoot), def.Key, val);
                if (def.Key.Equals("texture_detail", StringComparison.OrdinalIgnoreCase))
                    _qTex.SelectedValue = val == "default" ? "full" : val;
            };

            if (useSeg)
            {
                SegmentedControl seg = new SegmentedControl(def.Choices, _dpi) { Pal = _pal };
                seg.SelectedChanged += (s, e) =>
                {
                    row.IsModified = !string.Equals(seg.SelectedValue, "default", StringComparison.OrdinalIgnoreCase);
                    row.Invalidate();
                    persist(seg.SelectedValue);
                };
                row.GetValue = () => seg.SelectedValue;
                row.SetValue = (v) => { seg.SelectedValue = string.IsNullOrEmpty(v) ? "default" : v; row.IsModified = !string.Equals(seg.SelectedValue, "default", StringComparison.OrdinalIgnoreCase); row.Invalidate(); };
                row.AttachControl(seg);
            }
            else
            {
                ModernDropdown dd = new ModernDropdown(def.Choices, _dpi, 165) { Pal = _pal };
                dd.SelectedChanged += (s, e) =>
                {
                    row.IsModified = !string.Equals(dd.SelectedValue, "default", StringComparison.OrdinalIgnoreCase);
                    row.Invalidate();
                    persist(dd.SelectedValue);
                };
                row.GetValue = () => dd.SelectedValue;
                row.SetValue = (v) => { dd.SelectedValue = string.IsNullOrEmpty(v) ? "default" : v; row.IsModified = !string.Equals(dd.SelectedValue, "default", StringComparison.OrdinalIgnoreCase); row.Invalidate(); };
                row.AttachControl(dd);
            }
            return row;
        }

        private void FilterAdvanced()
        {
            if (!_advancedBuilt) return;
            string q = (_txtAdvSearch.Text ?? "").Trim().ToLowerInvariant();
            _advListHost.SuspendLayout();
            foreach (Control c in _advListHost.Controls)
            {
                SettingRowPanel row = c as SettingRowPanel;
                if (row == null) continue;
                bool catOk = _advFilter == "All"
                    || (_advFilter == "Modified" && row.IsModified)
                    || string.Equals(row.Category, _advFilter, StringComparison.OrdinalIgnoreCase);
                bool txtOk = q.Length == 0
                    || row.TitleText.ToLowerInvariant().Contains(q)
                    || row.SettingKey.ToLowerInvariant().Contains(q)
                    || row.DescText.ToLowerInvariant().Contains(q);
                row.Visible = catOk && txtOk;
            }
            _advListHost.ResumeLayout(true);
        }

        // ====================================================================
        // Page 3: LOGS
        // ====================================================================
        private void BuildLogsPage()
        {
            _pageLogs = new Panel { Dock = DockStyle.Fill, Visible = false };
            Panel bar = new Panel { Dock = DockStyle.Top, Height = S(42) };
            AccentButton bClr = new AccentButton("Clear") { Location = P(0, 4), Size = Z(82, 32) };
            AccentButton bCpy = new AccentButton("Copy") { Location = P(90, 4), Size = Z(82, 32) };
            AccentButton bDir = new AccentButton("Open Logs Folder") { Location = P(180, 4), Size = Z(140, 32) };
            bClr.Click += (s, e) => _txtConsole.Clear();
            bCpy.Click += (s, e) => { if (_txtConsole.TextLength > 0) Clipboard.SetText(_txtConsole.Text); };
            bDir.Click += (s, e) => OpenFolder(Path.Combine(_larpRoot, "logs"));
            bar.Controls.AddRange(new Control[] { bClr, bCpy, bDir });

            _txtConsole = new TextBox
            {
                Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                WordWrap = false, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Consolas", 8.8f)
            };
            _pageLogs.Controls.Add(_txtConsole);
            _pageLogs.Controls.Add(bar);
        }

        // ====================================================================
        // Page 4: GTX CARDS (Optional — selects bin\legacy\larp-legacy.exe)
        // ====================================================================
        private void BuildGtxPage()
        {
            _pageGtx = new Panel { Dock = DockStyle.Fill, Visible = false };

            CardPanel hero = MakeCard(true, S(84));
            hero.Dock = DockStyle.Top;
            Label lblTitle = new Label { Text = "GTX Cards (Optional Legacy Runtime)", UseMnemonic = false, Location = P(20, 14), AutoSize = true, Font = new Font("Segoe UI", 13.0f, FontStyle.Bold) };
            _titleLabels.Add(lblTitle);
            _lblGtxRuntimeStatus = new Label { Text = "", UseMnemonic = false, Location = P(20, 46), Size = Z(620, 20), AutoEllipsis = true, Font = new Font("Segoe UI", 8.6f) };
            _mutedLabels.Add(_lblGtxRuntimeStatus);

            Label lblGtxSwitch = new Label { Text = "Use larp-legacy.exe", UseMnemonic = false, Size = Z(126, 26), Top = S(29), TextAlign = ContentAlignment.MiddleRight, Font = new Font("Segoe UI", 8.8f, FontStyle.Bold) };
            _titleLabels.Add(lblGtxSwitch);
            _tgGtxEnable = new ToggleSwitch(_dpi) { Top = S(30) };
            _tgGtxEnable.CheckedChanged += (s, e) => { if (!_loadingUi) ApplyGtxToggle(_tgGtxEnable.Checked); };
            hero.Controls.AddRange(new Control[] { lblTitle, _lblGtxRuntimeStatus, lblGtxSwitch, _tgGtxEnable });
            hero.Resize += (s, e) =>
            {
                _tgGtxEnable.Left = hero.ClientSize.Width - _tgGtxEnable.Width - S(20);
                lblGtxSwitch.Left = _tgGtxEnable.Left - lblGtxSwitch.Width - S(8);
                _lblGtxRuntimeStatus.Width = Math.Max(S(200), lblGtxSwitch.Left - S(30));
            };

            CardPanel body = MakeCard(false, S(420));
            body.Dock = DockStyle.Fill;
            body.Padding = new Padding(S(20), S(16), S(20), S(16));

            Label lblStep1 = new Label { Text = "1. Click Your GTX Card", UseMnemonic = false, Dock = DockStyle.Top, Height = S(24), Font = new Font("Segoe UI", 10.2f, FontStyle.Bold) };
            _titleLabels.Add(lblStep1);

            FlowLayoutPanel cardGrid = new FlowLayoutPanel { Dock = DockStyle.Top, Height = S(108), FlowDirection = FlowDirection.LeftToRight, WrapContents = true, Padding = new Padding(0, S(6), 0, S(6)), BackColor = _pal.BgElevated };
            foreach (GtxCardSpec spec in GtxCardCatalog)
            {
                GtxCardSpec cap = spec;
                AccentButton btn = new AccentButton(cap.Name) { Size = Z(180, 34), Margin = new Padding(0, 0, S(8), S(8)) };
                btn.Click += (s, e) =>
                {
                    _cfg.GtxCard = cap.Name;
                    _cfg.GtxVram = cap.DefaultVram;
                    _loadingUi = true;
                    if (_segGtxVram != null) _segGtxVram.SelectedValue = _cfg.GtxVram;
                    _loadingUi = false;
                    RefreshGtxPageUi();
                    SaveConfigSilent();
                };
                _gtxCardButtons[cap.Name] = btn;
                cardGrid.Controls.Add(btn);
            }

            Label lblStep2 = new Label { Text = "2. Select Your Card VRAM", UseMnemonic = false, Dock = DockStyle.Top, Height = S(28), Font = new Font("Segoe UI", 10.2f, FontStyle.Bold) };
            _titleLabels.Add(lblStep2);

            Panel vramRow = new Panel { Dock = DockStyle.Top, Height = S(44), BackColor = _pal.BgElevated };
            _segGtxVram = new SegmentedControl(new[] { "4 GB", "6 GB", "8 GB+" }, _dpi) { Location = P(0, 4) };
            _segGtxVram.SelectedChanged += (s, e) =>
            {
                if (_loadingUi) return;
                _cfg.GtxVram = _segGtxVram.SelectedValue;
                RefreshGtxPageUi();
                SaveConfigSilent();
            };
            vramRow.Controls.Add(_segGtxVram);

            Label lblStep3 = new Label { Text = "3. What Will Be Applied", UseMnemonic = false, Dock = DockStyle.Top, Height = S(28), Font = new Font("Segoe UI", 10.2f, FontStyle.Bold) };
            _titleLabels.Add(lblStep3);

            _lblGtxApplySummary = new Label { Text = "", UseMnemonic = false, Dock = DockStyle.Top, Height = S(58), Font = new Font("Segoe UI", 8.8f) };
            _mutedLabels.Add(_lblGtxApplySummary);

            Panel actionRow = new Panel { Dock = DockStyle.Top, Height = S(48), BackColor = _pal.BgElevated };
            AccentButton btnApplyGtx = new AccentButton("Apply GTX Settings & Use larp-legacy.exe", true) { Location = P(0, 8), Size = Z(286, 36) };
            AccentButton btnRevertDefault = new AccentButton("Uncheck GTX (Use Default larp.exe)") { Location = P(296, 8), Size = Z(244, 36) };
            btnApplyGtx.Click += (s, e) => ApplyGtxSettings(_cfg.GtxCard, _cfg.GtxVram, true);
            btnRevertDefault.Click += (s, e) => ApplyGtxToggle(false);
            actionRow.Controls.AddRange(new Control[] { btnApplyGtx, btnRevertDefault });

            // DockStyle.Top stacks bottom-to-top.
            body.Controls.Add(actionRow);
            body.Controls.Add(_lblGtxApplySummary);
            body.Controls.Add(lblStep3);
            body.Controls.Add(vramRow);
            body.Controls.Add(lblStep2);
            body.Controls.Add(cardGrid);
            body.Controls.Add(lblStep1);

            _pageGtx.Controls.Add(body);
            _pageGtx.Controls.Add(MakeSpacer(S(10)));
            _pageGtx.Controls.Add(hero);
        }

        // ====================================================================
        // Helpers, Theme & Sync
        // ====================================================================
        private CardPanel MakeCard(bool topAccentBar, int height) { return new CardPanel { Width = S(700), Height = height, TopAccentBar = topAccentBar, Pal = _pal }; }
        private Panel MakeSpacer(int h) { return new Panel { Dock = DockStyle.Top, Height = h, BackColor = Color.Transparent }; }

        private FlowLayoutPanel MakeRowsHost(Control parent)
        {
            FlowLayoutPanel flp = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(0, 0, S(6), S(8)) };
            flp.HandleCreated += (s, e) => NativeApi.SetDarkScrollbar(flp.Handle, _pal.IsDark);
            flp.Resize += (s, e) => ResizeFlowChildren(flp);
            parent.Controls.Add(flp);
            return flp;
        }

        private void ResizeFlowChildren(FlowLayoutPanel flp)
        {
            int w = Math.Max(S(460), flp.ClientSize.Width - S(18));
            flp.SuspendLayout();
            foreach (Control c in flp.Controls) if (c.Width != w) c.Width = w;
            flp.ResumeLayout(false);
        }

        private void AddRow(FlowLayoutPanel host, string title, string desc, Control rightCtrl, bool compact = false)
        {
            SettingRowPanel row = new SettingRowPanel("", "", title, desc, _dpi, compact) { Width = S(680), Pal = _pal };
            row.AttachControl(rightCtrl);
            host.Controls.Add(row);
        }

        private void SwitchPage(string name)
        {
            _pagePlay.Visible = name == "Play";
            _pageMods.Visible = name == "Mods";
            _pageSetup.Visible = name == "Setup";
            _pageSettings.Visible = name == "Settings";
            _pageLogs.Visible = name == "Logs";
            _pageGtx.Visible = name == "Gtx";
            _pageRadio.Visible = name == "Radio";
            _navPlay.Active = name == "Play";
            _navMods.Active = name == "Mods";
            _navSetup.Active = name == "Setup";
            _navSettings.Active = name == "Settings";
            _navLogs.Active = name == "Logs";
            _navGtx.Active = name == "Gtx";
            _navRadio.Active = name == "Radio";
            _navPlay.Invalidate(); _navMods.Invalidate(); _navSetup.Invalidate(); _navSettings.Invalidate(); _navLogs.Invalidate(); _navGtx.Invalidate(); _navRadio.Invalidate();
            if (name == "Settings") SwitchSettingsSub("up");
            if (name == "Gtx") RefreshGtxPageUi();
            if (name == "Mods") RefreshModsList();
            if (name == "Radio") RefreshRadioLists();
        }

        private void SwitchSettingsSub(string sub)
        {
            _subUp.Visible = sub == "up";
            _subGfx.Visible = sub == "gfx";
            _subCtrl.Visible = sub == "ctrl";
            _subAdv.Visible = sub == "adv";
            _subBtnUp.Primary = sub == "up";
            _subBtnGfx.Primary = sub == "gfx";
            _subBtnCtrl.Primary = sub == "ctrl";
            _subBtnAdv.Primary = sub == "adv";
            _subBtnUp.Invalidate(); _subBtnGfx.Invalidate(); _subBtnCtrl.Invalidate(); _subBtnAdv.Invalidate();
        }

        private void ApplyTheme()
        {
            BackColor = _pal.Bg; ForeColor = _pal.Fg;
            _topBar.BackColor = _pal.BgElevated;
            _bottomBar.BackColor = _pal.BgElevated;
            _contentHost.BackColor = _pal.Bg;
            _pagePlay.BackColor = _pal.Bg; _pageMods.BackColor = _pal.Bg; _pageSetup.BackColor = _pal.Bg; _pageSettings.BackColor = _pal.Bg; _pageLogs.BackColor = _pal.Bg; _pageGtx.BackColor = _pal.Bg; _pageRadio.BackColor = _pal.Bg;
            if (_lstRadioPlaylists != null) { _lstRadioPlaylists.BackColor = _pal.Surface; _lstRadioPlaylists.ForeColor = _pal.Fg; }
            if (_lstRadioTracks != null) { _lstRadioTracks.BackColor = _pal.Surface; _lstRadioTracks.ForeColor = _pal.Fg; }
            if (_bentoGrid != null) _bentoGrid.BackColor = _pal.Bg;
            _btnThemeToggle.Text = _pal.IsDark ? "Theme: Dark" : "Theme: Light";
            NativeApi.SetTitleBarTheme(Handle, _pal.IsDark);
            ApplyThemeRecursive(this);
            _topBar.Invalidate();
            _bottomBar.Invalidate();
            _brandLogoPanel.Invalidate();
        }

        private void ApplyThemeRecursive(Control root)
        {
            foreach (Control c in root.Controls)
            {
                if (c is NavButton) { ((NavButton)c).Pal = _pal; c.Invalidate(); }
                else if (c is AccentButton) { ((AccentButton)c).Pal = _pal; c.Invalidate(); }
                else if (c is ToggleSwitch) { ((ToggleSwitch)c).Pal = _pal; c.Invalidate(); }
                else if (c is SegmentedControl) { ((SegmentedControl)c).Pal = _pal; c.Invalidate(); }
                else if (c is ModernDropdown) { ((ModernDropdown)c).Pal = _pal; c.Invalidate(); }
                else if (c is CardPanel) { ((CardPanel)c).Pal = _pal; c.BackColor = _pal.BgElevated; c.Invalidate(); }
                else if (c is SettingRowPanel) { ((SettingRowPanel)c).Pal = _pal; c.BackColor = _pal.BgElevated; c.Invalidate(); }
                else if (c is TableLayoutPanel) { c.BackColor = _pal.Bg; }
                else if (c is TextBox) { c.BackColor = _pal.Surface; c.ForeColor = _pal.Fg; if (c.IsHandleCreated) NativeApi.SetDarkScrollbar(c.Handle, _pal.IsDark); }
                else if (c is FlowLayoutPanel) { c.BackColor = (c.Parent is CardPanel) ? _pal.BgElevated : _pal.Bg; if (c.IsHandleCreated) NativeApi.SetDarkScrollbar(c.Handle, _pal.IsDark); }
                else if (c is Label)
                {
                    if (c.Tag as string == "status_ok") c.ForeColor = _pal.Ok;
                    else if (c.Tag as string == "status_warn") c.ForeColor = _pal.Warn;
                    else if (c.Tag as string == "brand_gold") c.ForeColor = _pal.Accent;
                    else if (_mutedLabels.Contains((Label)c)) c.ForeColor = _pal.FgMuted;
                    else c.ForeColor = _pal.Fg;
                }
                else if (c is Panel && c != _topBar && c != _bottomBar && c != _brandLogoPanel)
                {
                    c.BackColor = (c.Parent == _topBar || c.Parent == _bottomBar || c.Parent is CardPanel || c.Parent is SettingRowPanel) ? _pal.BgElevated : _pal.Bg;
                }
                ApplyThemeRecursive(c);
            }
        }

        private void NormalizeFgBackend()
        {
            if (string.Equals(_cfg.FrameGenerator, "dlss", StringComparison.OrdinalIgnoreCase) && IsMultiFg(_cfg.FrameGen))
                _cfg.FrameGenerator = "dlss-mfg";
        }

        private static bool IsMultiFg(string frameGen) { return frameGen == "3x" || frameGen == "4x" || frameGen == "5x" || frameGen == "6x"; }

        // Frame Generator list follows the frame count: 2x = single-frame backends, 3x-6x = multi-frame backends (all GPUs unlocked).
        private static string[] FgBackendItemsFor(string frameGen)
        {
            if (frameGen == "2x") return new[] { "Auto", "dlss", "dlss-mfg", "fsr", "xess", "mvfg", "ditto" };
            if (IsMultiFg(frameGen)) return new[] { "dlss-mfg", "xess", "mvfg" };
            return new[] { "Auto", "dlss", "dlss-mfg", "mvfg", "fsr", "xess", "ditto" };
        }

        // Warns when the active FG backend lacks required vendor DLLs (mvfg needs no vendor files).
        private void NotifyMissingFgDlls()
        {
            string fb = EffectiveFgBackend();
            if (fb == "dlss-mfg" && NeedsExternalMfg() && (!HasExternalMfgDll() || !HasDlssFg() || !HasStreamline()))
            {
                MessageBox.Show(
                    "DLSS MFG on RTX 30/20 needs bin\\mfg\\winmm.dll + Streamline DLLs.\nUse the \"Download MFG Unlocker\" button on the Play page (1-click auto-install), or pick mvfg / fsr / xess.\n\n---\nDLSS MFG di RTX 30/20 butuh bin\\mfg\\winmm.dll + DLL Streamline. Tekan \"Download MFG Unlocker\" di halaman Play (otomatis 1 klik), atau pilih mvfg / fsr / xess.",
                    "Daru — Frame Generation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if ((fb == "dlss" || fb == "dlss-mfg") && !HasDlssFg())
            {
                MessageBox.Show(string.Format(
                    "Frame generator \"{0}\" needs bin\\dlss\\nvngx_dlssg.dll, which is missing.\nUse the \"Download DLSS FG\" button on the Play page, or pick mvfg (no extra files).\n\n---\nFile bin\\dlss\\nvngx_dlssg.dll untuk \"{0}\" belum ada. Tekan \"Download DLSS FG\" di halaman Play, atau pilih mvfg.",
                    fb), "Daru — Frame Generation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (fb == "xess" && !HasXessFg())
            {
                MessageBox.Show(
                    "Frame generator \"xess\" needs bin\\xess\\libxess_fg.dll and libxell.dll, which are missing.\nUse the \"Download XeSS\" button on the Play page or Setup page.\n\n---\nFile bin\\xess\\libxess_fg.dll & libxell.dll belum ada. Tekan \"Download XeSS\" di halaman Play atau Setup.",
                    "Daru — Frame Generation", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // Swaps the dropdown items (Play + Settings) and resets an unlisted backend to the multiplier default. Raises no events.
        private void RefreshFgBackendItems()
        {
            string[] items = FgBackendItemsFor(_cfg.FrameGen);
            if (!items.Any(x => string.Equals(x, _cfg.FrameGenerator, StringComparison.OrdinalIgnoreCase)))
                _cfg.FrameGenerator = IsMultiFg(_cfg.FrameGen) ? (_gpu.IsNvidiaAdaOrNewer ? "dlss-mfg" : "mvfg") : "Auto";
            foreach (ModernDropdown dd in new[] { _qFgBackend, _ddFgBackend })
            {
                if (dd == null) continue;
                dd.Items.Clear();
                dd.Items.AddRange(items);
                dd.SelectedValue = _cfg.FrameGenerator;
                dd.Invalidate();
            }
        }

        // "dlss-mfg": DLSS Frame Generation (NGX) + built-in MFG Unlocker (2x-6x, unlocked across GPUs).
        private bool IsDlssMfg()
        {
            return string.Equals(_cfg.FrameGenerator, "dlss-mfg", StringComparison.OrdinalIgnoreCase);
        }

        private bool UseLegacyBinary()
        {
            return _cfg.GtxMode;
        }

        private string RawBaseGpuMode()
        {
            if (!_cfg.GtxMode)
            {
                string v = string.IsNullOrEmpty(_cfg.GpuMode) ? "Auto" : _cfg.GpuMode;
                if (v.StartsWith("Legacy", StringComparison.OrdinalIgnoreCase)) return "Legacy";
                if (v.StartsWith("No-RT", StringComparison.OrdinalIgnoreCase)) return "No-RT";
                return "Standard";
            }
            return FindGtxCard(_cfg.GtxCard).RequiresMeshEmu ? "Legacy" : "No-RT";
        }

        private string EffectiveGpuMode()
        {
            if (!UseLegacyBinary()) return "Standard";
            return RawBaseGpuMode();
        }

        private bool IsEffectiveRtOn()
        {
            return !UseLegacyBinary() && _cfg.RayTracing;
        }

        private string GetRtSummaryDesc()
        {
            return IsEffectiveRtOn()
                ? "Output size \u00B7 RT ON (Full DXR lighting)"
                : "Output size \u00B7 RT OFF (No-RT mode)";
        }

        private string GetRtShortStatus()
        {
            if (IsEffectiveRtOn()) return "ON (Full RT)";
            if (!UseLegacyBinary()) return "OFF (larp.exe)";
            return RawBaseGpuMode() == "Legacy" ? "OFF (Legacy)" : "OFF (GTX No-RT)";
        }

        private void SyncRtControls()
        {
            bool rtOn = IsEffectiveRtOn();
            if (_qRt != null) _qRt.Checked = rtOn;
            if (_tgRt != null) _tgRt.Checked = rtOn;
            if (_lblRtStatus != null) _lblRtStatus.Text = GetRtShortStatus();
            if (_lblResRtDesc != null) _lblResRtDesc.Text = GetRtSummaryDesc();
        }

        private string GetGpuModeSummaryDesc()
        {
            string opt = Get6GbSummary();
            if (!UseLegacyBinary())
                return opt + " \u00B7 Default bin\\larp.exe" + (_cfg.RayTracing ? " (Full RT)" : " (RT OFF)");
            GtxCardSpec card = FindGtxCard(_cfg.GtxCard);
            return opt + " \u00B7 GTX ON: " + card.Name + " -> larp-legacy.exe" + (card.RequiresMeshEmu ? " + meshemu" : "");
        }

        private static double ParseScale(string v)
        {
            double d;
            return double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0.0;
        }

        private string EffectiveVramMode()
        {
            if (string.Equals(_cfg.VramMode, "4 GB", StringComparison.OrdinalIgnoreCase)) return "4 GB";
            if (string.Equals(_cfg.VramMode, "936p", StringComparison.OrdinalIgnoreCase)) return "936p";
            if (string.Equals(_cfg.VramMode, "6 GB", StringComparison.OrdinalIgnoreCase)) return "6 GB";
            if (string.Equals(_cfg.VramMode, "Off", StringComparison.OrdinalIgnoreCase)) return "Off";
            return _gpu.RecommendedVramMode;
        }

        private bool Is4GbPackageIntact()
        {
            double sc = ParseScale(_cfg.UpscalerScale);
            return string.Equals(_cfg.Console, "series-s", StringComparison.OrdinalIgnoreCase)
                && string.Equals(_cfg.StreamBudget, "Auto", StringComparison.OrdinalIgnoreCase)
                && sc > 0.0 && sc <= 0.5801;
        }

        private bool Is6GbPackageIntact()
        {
            double sc = ParseScale(_cfg.UpscalerScale);
            return string.Equals(_cfg.Console, "series-s", StringComparison.OrdinalIgnoreCase)
                && string.Equals(_cfg.StreamBudget, "Auto", StringComparison.OrdinalIgnoreCase)
                && sc > 0.0 && sc <= 0.6671;
        }

        private string Get6GbSummary()
        {
            string eff = EffectiveVramMode();
            string autoTag = string.Equals(_cfg.VramMode, "Auto", StringComparison.OrdinalIgnoreCase) ? "Auto \u2192 " : "";
            if (eff == "Off") return autoTag + "VRAM Preset OFF";
            string scale = string.IsNullOrEmpty(_cfg.UpscalerScale) ? "?" : _cfg.UpscalerScale;
            string cons = string.Equals(_cfg.Console, "series-x", StringComparison.OrdinalIgnoreCase) ? "Series X" : "Series S";
            if (eff == "936p")
                return autoTag + "936p: " + cons + " \u00B7 Auto \u00B7 " + scale;
            if (eff == "4 GB")
            {
                string s4 = autoTag + "4 GB: " + cons + " \u00B7 Auto \u00B7 " + scale;
                return Is4GbPackageIntact() ? s4 : s4 + " (custom)";
            }
            string s6 = autoTag + "6 GB: " + cons + " \u00B7 Auto \u00B7 " + scale;
            return Is6GbPackageIntact() ? s6 : s6 + " (custom)";
        }

        private string Get6GbShortStatus()
        {
            string eff = EffectiveVramMode();
            if (eff == "Off") return "OFF";
            string cons = string.Equals(_cfg.Console, "series-x", StringComparison.OrdinalIgnoreCase) ? "Series X" : "Series S";
            string scale = string.IsNullOrEmpty(_cfg.UpscalerScale) ? "?" : _cfg.UpscalerScale;
            if (eff == "936p")
                return cons + "\n936p \u00B7 " + scale;
            if (eff == "4 GB")
            {
                return cons + "\nAuto \u00B7 " + scale + (Is4GbPackageIntact() ? "" : " *");
            }
            return cons + "\nAuto \u00B7 " + scale + (Is6GbPackageIntact() ? "" : " *");
        }

        private void RefreshGpuTileDesc()
        {
            if (_lblGpuTileDesc != null) _lblGpuTileDesc.Text = GetGpuModeSummaryDesc();
            if (_lbl6GbStatus != null) _lbl6GbStatus.Text = Get6GbShortStatus();
            if (_lblRtStatus != null) _lblRtStatus.Text = GetRtShortStatus();
            if (_lblResRtDesc != null) _lblResRtDesc.Text = GetRtSummaryDesc();
        }

        private void ApplyRayTracingToggle(bool enabled)
        {
            _loadingUi = true;
            try
            {
                if (enabled)
                {
                    if (_gpu.IsGtx16 || _gpu.IsLegacyNoMesh)
                    {
                        _cfg.RayTracing = false;
                        MessageBox.Show(
                            "Hardware Ray Tracing requires a DXR 1.1 GPU (RTX 20xx+ or Radeon RX 6000+).\n" +
                            "Detected GPU: " + _gpu.Name + ".",
                            "Daru — Ray Tracing", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    else
                    {
                        _cfg.RayTracing = true;
                        _cfg.GtxMode = false;
                        if (RawBaseGpuMode() != "Standard" || _cfg.GpuMode.StartsWith("No-RT", StringComparison.OrdinalIgnoreCase) || _cfg.GpuMode.StartsWith("Legacy", StringComparison.OrdinalIgnoreCase))
                        {
                            _cfg.GpuMode = "Auto";
                            if (_qGpuMode != null) _qGpuMode.SelectedValue = _cfg.GpuMode;
                            if (_ddGpuMode != null) _ddGpuMode.SelectedValue = _cfg.GpuMode;
                        }
                        if (_qGtxMode != null) _qGtxMode.Checked = false;
                        if (_tgGtxEnable != null) _tgGtxEnable.Checked = false;
                    }
                }
                else
                {
                    _cfg.RayTracing = false;
                }
                SyncRtControls();
                RefreshGpuTileDesc();
                RefreshGtxPageUi();
            }
            finally { _loadingUi = false; }
            SaveConfigSilent();
            RefreshReadiness();
        }

        private void ApplyGpuModeChange(string mode, bool fromUser)
        {
            _loadingUi = true;
            try
            {
                _cfg.GpuMode = string.IsNullOrEmpty(mode) ? "Auto" : mode;
                bool pickedGtx = _cfg.GpuMode.StartsWith("No-RT", StringComparison.OrdinalIgnoreCase)
                    || _cfg.GpuMode.StartsWith("Legacy", StringComparison.OrdinalIgnoreCase);
                _cfg.GtxMode = pickedGtx;
                if (pickedGtx)
                {
                    _cfg.RayTracing = false;
                    if (_cfg.GpuMode.StartsWith("Legacy", StringComparison.OrdinalIgnoreCase) && !FindGtxCard(_cfg.GtxCard).RequiresMeshEmu)
                        _cfg.GtxCard = "GTX 1050 / 1050 Ti";
                    else if (_cfg.GpuMode.StartsWith("No-RT", StringComparison.OrdinalIgnoreCase) && FindGtxCard(_cfg.GtxCard).RequiresMeshEmu)
                        _cfg.GtxCard = "GTX 1650";
                }
                else if (fromUser && mode != null && mode.StartsWith("Standard", StringComparison.OrdinalIgnoreCase))
                {
                    _cfg.RayTracing = true;
                }
                if (_qGpuMode != null) _qGpuMode.SelectedValue = _cfg.GpuMode;
                if (_ddGpuMode != null) _ddGpuMode.SelectedValue = _cfg.GpuMode;
                if (_qGtxMode != null) _qGtxMode.Checked = _cfg.GtxMode;
                if (_tgGtxEnable != null) _tgGtxEnable.Checked = _cfg.GtxMode;
                SyncRtControls();
                RefreshGpuTileDesc();
                RefreshGtxPageUi();
                if (fromUser && _cfg.GtxMode && string.Equals(_cfg.Upscaler, "dlss", StringComparison.OrdinalIgnoreCase))
                {
                    _cfg.Upscaler = "fsr";
                    if (_qUpscaler != null) _qUpscaler.SelectedValue = "fsr";
                    if (_segUpscaler != null) _segUpscaler.SelectedValue = "fsr";
                }
            }
            finally { _loadingUi = false; }
            SaveConfigSilent();
            RefreshReadiness();
        }

        private string GetFgSummaryDesc()
        {
            if (_cfg.FrameGen == "off") return "Off (Native FPS).";
            string b = EffectiveFgBackend();
            if (b == "dlss-mfg")
            {
                if (!NeedsExternalMfg())
                    return string.Format("Active: DLSS FG {0} + built-in MFG Unlocker.", _cfg.FrameGen);
                return HasExternalMfgDll()
                    ? string.Format("Active: DLSS FG {0} + Universal MFG Unlocker (winmm.dll).", _cfg.FrameGen)
                    : string.Format("DLSS FG {0} (RTX 30/20) \u2014 click Download MFG Unlocker.", _cfg.FrameGen);
            }
            if (b == "xess")
                return IsMultiFg(_cfg.FrameGen)
                    ? string.Format("Active: XeSS FG {0} + built-in XeSS MFG Unlocker (XeLL).", _cfg.FrameGen)
                    : "Active: XeSS FG 2x (XeLL latency reduction).";
            if (IsMultiFg(_cfg.FrameGen))
                return string.Format("Active: {0} {1} (any GPU).", b.ToUpperInvariant(), _cfg.FrameGen);
            return string.Format("Active: {0} 2x.", b == "dlss" ? "DLSS FG" : b.ToUpperInvariant());
        }

        private void PopulateControls()
        {
            _loadingUi = true;
            try
            {
                NormalizeFgBackend();
                RefreshFgBackendItems();
                string res = (_cfg.Resolution == "Auto" || string.IsNullOrEmpty(_cfg.Resolution))
                    ? string.Format("{0}x{1}", _nativeRes.Width, _nativeRes.Height) : _cfg.Resolution;
                _qRes.SelectedValue = res;
                _qFps.SelectedValue = _cfg.FpsCap;
                if (_qConsole != null) _qConsole.SelectedValue = string.Equals(_cfg.Console, "series-x", StringComparison.OrdinalIgnoreCase) ? "Series X" : "Series S";
                _qUpscaler.SelectedValue = _cfg.Upscaler;
                _qScale.SelectedValue = _cfg.UpscalerScale;
                _qFg.SelectedValue = (_cfg.FrameGen == "2x" || IsMultiFg(_cfg.FrameGen)) ? _cfg.FrameGen : "off";
                _qFgBackend.SelectedValue = _cfg.FrameGenerator;
                string effVramSync = EffectiveVramMode();
                _qOpt4Gb.Checked = (effVramSync == "4 GB");
                _qOpt6Gb.Checked = (effVramSync == "6 GB");
                if (_qGtxMode != null) _qGtxMode.Checked = _cfg.GtxMode;
                if (_qGpuMode != null) _qGpuMode.SelectedValue = _cfg.GpuMode;
                if (_ddGpuMode != null) _ddGpuMode.SelectedValue = _cfg.GpuMode;
                SyncRtControls();
                RefreshGpuTileDesc();
                RefreshGtxPageUi();

                _segUpscaler.SelectedValue = _cfg.Upscaler;
                _ddScale.SelectedValue = _cfg.UpscalerScale;
                _ddDlssPreset.SelectedValue = _cfg.DlssPreset;
                _ddFgGen.SelectedValue = _cfg.FrameGen;
                _ddFgBackend.SelectedValue = _cfg.FrameGenerator;
                _segReflex.SelectedValue = _cfg.Reflex;
                if (_tgReflex2 != null) _tgReflex2.Checked = _cfg.Reflex2;
                if (_tgDlssRr != null) _tgDlssRr.Checked = _cfg.DlssRr;
                if (_ddRrPreset != null) _ddRrPreset.SelectedValue = string.IsNullOrEmpty(_cfg.DlssRrPreset) ? "F" : _cfg.DlssRrPreset;
                _ddSharpening.SelectedValue = _cfg.Sharpening;

                _tgOpt4Gb.Checked = (effVramSync == "4 GB");
                _tgOpt6Gb.Checked = (effVramSync == "6 GB");
                _segConsole.SelectedValue = _cfg.Console;
                _segDisplayMode.SelectedValue = _cfg.DisplayMode;
                _segForceAf.SelectedValue = _cfg.ForceAf;
                _segAfterLaunch.SelectedValue = _cfg.AfterLaunch;
                _ddStreamBudget.SelectedValue = _cfg.StreamBudget;
                _tgSkipIntro.Checked = _cfg.SkipIntro;
                _tgHdr.Checked = _cfg.HdrOutput;
                _tgForce60.Checked = _cfg.Force60Hz;
                _tgNoTearing.Checked = _cfg.NoTearing;
                _tgTrainer.Checked = _cfg.Trainer;
                _tgStrictAlias.Checked = _cfg.StrictTiledAlias;

                _segPrompts.SelectedValue = _cfg.Prompts;
                if (_segControlsMode != null) _segControlsMode.SelectedValue = _cfg.ControlsMode;
                if (_segMouseCamera != null) _segMouseCamera.SelectedValue = _cfg.MouseCamera;
                if (_segMapMouse != null) _segMapMouse.SelectedValue = _cfg.MapMouse;
                _tgDualSense.Checked = _cfg.DualSense;
            }
            finally { _loadingUi = false; }
        }

        private void LoadIniRows()
        {
            bool prevLoading = _loadingUi;
            _loadingUi = true;
            try
            {
                Dictionary<string, string> map = GameSettingsIni.Load(GameSettingsIni.GetPath(_larpRoot));
                foreach (SettingRowPanel row in _iniRows)
                {
                    string v;
                    row.SetValue(map.TryGetValue(row.SettingKey, out v) ? v : "default");
                }
                string texVal;
                _qTex.SelectedValue = map.TryGetValue("texture_detail", out texVal) ? texVal : "full";
                string crowdVal, trafficVal;
                if (_qCrowd != null) _qCrowd.SelectedValue = (map.TryGetValue("crowd_density", out crowdVal) && !string.IsNullOrEmpty(crowdVal) && !crowdVal.Equals("default", StringComparison.OrdinalIgnoreCase)) ? crowdVal : "100%";
                if (_qTraffic != null) _qTraffic.SelectedValue = (map.TryGetValue("traffic_density", out trafficVal) && !string.IsNullOrEmpty(trafficVal) && !trafficVal.Equals("default", StringComparison.OrdinalIgnoreCase)) ? trafficVal : "100%";
            }
            finally { _loadingUi = prevLoading; }
        }

        private void ResetAllIniDefaults()
        {
            var updates = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (SettingDef d in SettingsCatalog.MainGraphicsDefs.Concat(SettingsCatalog.AdvancedGraphicsDefs))
                updates[d.Key] = "default";
            GameSettingsIni.Save(GameSettingsIni.GetPath(_larpRoot), updates);
            LoadIniRows();
        }

        private void RestoreIniBackup()
        {
            string ini = GameSettingsIni.GetPath(_larpRoot), bak = ini + ".launcher.bak";
            if (!File.Exists(bak)) { MessageBox.Show("No backup exists yet.", "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            File.Copy(bak, ini, true);
            LoadIniRows();
        }

        private bool HasDlssCore() { return File.Exists(Path.Combine(_larpRoot, @"bin\dlss\nvngx_dlss.dll")); }
        private bool HasDlssFg() { return File.Exists(Path.Combine(_larpRoot, @"bin\dlss\nvngx_dlssg.dll")); }
        private bool HasStreamline() { return File.Exists(Path.Combine(_larpRoot, @"bin\streamline\sl.interposer.dll")) && File.Exists(Path.Combine(_larpRoot, @"bin\streamline\sl.dlss_g.dll")); }
        private bool HasFsr()
        {
            return File.Exists(Path.Combine(_larpRoot, @"bin\fsr\amd_fidelityfx_loader_dx12.dll"))
                && File.Exists(Path.Combine(_larpRoot, @"bin\fsr\amd_fidelityfx_upscaler_dx12.dll"))
                && File.Exists(Path.Combine(_larpRoot, @"bin\fsr\amd_fidelityfx_framegeneration_dx12.dll"));
        }
        private bool HasXessCore() { return File.Exists(Path.Combine(_larpRoot, @"bin\xess\libxess.dll")); }
        private bool HasXessFg()
        {
            return File.Exists(Path.Combine(_larpRoot, @"bin\xess\libxess_fg.dll"))
                && File.Exists(Path.Combine(_larpRoot, @"bin\xess\libxell.dll"));
        }
        private bool HasExternalMfgDll()
        {
            return File.Exists(Path.Combine(_larpRoot, @"bin\mfg\winmm.dll"))
                || File.Exists(Path.Combine(_larpRoot, @"bin\mfg\MFGUnlocker.dll"))
                || File.Exists(Path.Combine(_larpRoot, @"mfg\winmm.dll"))
                || File.Exists(Path.Combine(_larpRoot, @"bin\winmm.dll"));
        }
        private bool NeedsExternalMfg() { return !_gpu.IsNvidiaAdaOrNewer; }

        private string EffectiveFgBackend()
        {
            if (_cfg.FrameGen == "off") return "off";
            if (IsDlssMfg()) return "dlss-mfg";
            if (!string.Equals(_cfg.FrameGenerator, "Auto", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(_cfg.FrameGenerator, "dlss", StringComparison.OrdinalIgnoreCase) && _cfg.FrameGen != "2x")
                    return "dlss-mfg";
                return _cfg.FrameGenerator;
            }
            if (_gpu.IsNvidia)
            {
                if (_cfg.FrameGen == "2x") return _gpu.IsNvidiaAdaOrNewer ? "dlss" : "fsr";
                return "mvfg";
            }
            return _cfg.FrameGen == "2x" ? "fsr" : "mvfg";
        }

        private static bool HasHighPerfGpuPref(string larpExe)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"))
                {
                    if (k == null) return false;
                    string v = k.GetValue(Path.GetFullPath(larpExe)) as string;
                    return !string.IsNullOrEmpty(v) && v.IndexOf("GpuPreference=2", StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        private void SetSetupStatusTag(Label lbl, bool? hasIssue)
        {
            if (lbl == null) return;
            if (!hasIssue.HasValue) { lbl.Tag = null; lbl.ForeColor = _pal.FgMuted; return; }
            lbl.Tag = hasIssue.Value ? "status_warn" : "status_ok";
            lbl.ForeColor = hasIssue.Value ? _pal.Warn : _pal.Ok;
        }

        private void RefreshReadiness()
        {
            var ms = NativeApi.GetMemoryStatus();
            double freeRamGb = ms.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
            _lblFactsBar.Text = string.Format("{0} ({1:F1} GB)  \u00B7  {2} Threads  \u00B7  {3}x{4} {5}Hz  \u00B7  {6:F1} GB RAM free  \u00B7  {7}",
                _gpu.Name.Replace("NVIDIA GeForce ", ""), _gpu.VramGB, _logicalCores, _nativeRes.Width, _nativeRes.Height, _nativeHz, freeRamGb, _larpRoot);

            if (_lblFgTileDesc != null) _lblFgTileDesc.Text = GetFgSummaryDesc();
            RefreshGpuTileDesc();

            string effMode = EffectiveGpuMode();
            bool isLegacyBin = UseLegacyBinary();
            string larpExe = Path.Combine(_larpRoot, isLegacyBin ? @"bin\legacy\larp-legacy.exe" : @"bin\larp.exe");
            bool hasExe = File.Exists(larpExe);
            bool hasMeshemu = !isLegacyBin || effMode != "Legacy" || File.Exists(Path.Combine(_larpRoot, @"bin\legacy\meshemu\d3d12.dll"));
            bool hasGame = !string.IsNullOrEmpty(_gameDir) && File.Exists(Path.Combine(_gameDir, "game_scarlett_master.exe"));
            bool hasDlss = HasDlssCore();
            bool hasDlssFg = HasDlssFg();
            bool hasStreamline = HasStreamline();
            bool hasFsr = HasFsr();
            bool hasXess = HasXessCore();
            bool hasXessFg = HasXessFg();
            bool hasMfg = HasExternalMfgDll();
            bool hasGpuPref = hasExe && HasHighPerfGpuPref(larpExe);

            if (_lblGameDirVal != null) _lblGameDirVal.Text = hasGame ? _gameDir : "Not set";
            if (_lblGpuPrefVal != null) _lblGpuPrefVal.Text = hasGpuPref ? "High-Perf (OK)" : "Default (Not set)";
            if (_lblMfgVal != null) _lblMfgVal.Text = hasMfg ? "Installed (OK)" : "Not installed";
            if (_lblUpscalerRuntimeState != null)
            {
                _lblUpscalerRuntimeState.Text = string.Format("DLSS {0} \u00B7 FSR {1} \u00B7 XeSS {2}",
                    hasDlss ? (hasDlssFg ? "OK" : "NoFG") : "No",
                    hasFsr ? "OK" : "No",
                    (hasXess && hasXessFg) ? "OK" : (hasXess ? "NoFG" : "No"));
            }
            if (_lblNvHeapVal != null)
            {
                _lblNvHeapVal.Text = !_gpu.IsNvidia ? "N/A"
                    : (_nvShaderHeapMb.HasValue
                        ? (_nvShaderHeapMb.Value >= 1024 ? _nvShaderHeapMb.Value + " MiB (OK)" : _nvShaderHeapMb.Value + " MiB (Default)")
                        : "Checking...");
            }
            if (_lblSavesVal != null)
                _lblSavesVal.Text = HasAnyFile(Path.Combine(_larpRoot, @"data\7952987A\saves")) ? "Saves present" : "Empty";
            string cacheSubDir = isLegacyBin ? @"cache\legacy" : "cache";
            bool warmCache = HasWarmPipelineCache(cacheSubDir);
            bool needsPreload = hasExe && (!warmCache || HasNeedsPreloadFlag(cacheSubDir) || NeedsExePreload(larpExe, cacheSubDir));
            if (_lblCacheVal != null)
                _lblCacheVal.Text = needsPreload ? (warmCache ? "Update needed" : "Not compiled") : "Ready (Warm)";

            bool pfMissing, pfLowCommit;
            long pfTotalPhysMb, pfCommitLimitMb, pfSizeMb;
            string pfSummary, pfHeroMsg;
            QueryPagefileStatus(out pfMissing, out pfLowCommit, out pfTotalPhysMb, out pfCommitLimitMb, out pfSizeMb, out pfSummary, out pfHeroMsg);
            if (_lblPagefileVal != null) _lblPagefileVal.Text = pfSummary;

            long freeDiskGb = GetFreeDiskGb(_larpRoot);
            _lastCheckedFreeDiskGb = freeDiskGb;
            double freeDiskExact = GetFreeDiskGbExact(_larpRoot);
            int dstorageCapPreview = ComputeDstorageCapGb(freeDiskGb);
            bool lowDiskCrit = freeDiskGb < 6;
            bool lowDiskSubopt = !lowDiskCrit && freeDiskGb < 10;
            if (!lowDiskCrit && !lowDiskSubopt) _diskSuboptPrompted = false;
            SyncDiskWatchTimer(lowDiskCrit || lowDiskSubopt);
            string rootDriveLabel = Path.GetPathRoot(Path.GetFullPath(_larpRoot));
            if (_lblDiskVal != null)
            {
                _lblDiskVal.Text = lowDiskCrit
                    ? string.Format(CultureInfo.InvariantCulture, "{0:F1} GB (Low \u2014 Free 10+ GB)", freeDiskExact)
                    : (lowDiskSubopt
                        ? string.Format(CultureInfo.InvariantCulture, "{0:F1} GB (Tight \u2014 Free 10+ GB)", freeDiskExact)
                        : string.Format(CultureInfo.InvariantCulture, "{0:F1} GB (OK \u00B7 {1} GB cache)", freeDiskExact, dstorageCapPreview));
            }

            string fgBack = EffectiveFgBackend();
            bool needDlss = string.Equals(_cfg.Upscaler, "dlss", StringComparison.OrdinalIgnoreCase) && !hasDlss;
            bool needFsr = (string.Equals(_cfg.Upscaler, "fsr", StringComparison.OrdinalIgnoreCase) || fgBack == "fsr") && !hasFsr;
            bool needMfg = fgBack == "dlss-mfg" && NeedsExternalMfg() && !hasMfg;
            bool needFgDll = (fgBack == "dlss" || fgBack == "dlss-mfg") && (!hasDlssFg || (fgBack == "dlss-mfg" && NeedsExternalMfg() && !hasStreamline)); // mvfg = the layer's own FG (mvfg.rs): no vendor runtime
            bool needXess = string.Equals(_cfg.Upscaler, "xess", StringComparison.OrdinalIgnoreCase) && !hasXess;
            bool needXessFg = string.Equals(fgBack, "xess", StringComparison.OrdinalIgnoreCase) && !hasXessFg;
            bool needNvHeap = _gpu.IsNvidia && _nvShaderHeapMb.HasValue && _nvShaderHeapMb.Value < 1024;

            List<string> issueNames = new List<string>();
            if (!hasGame) issueNames.Add("Game Folder");
            if (needDlss || needFsr || needFgDll || needXess || needXessFg || needMfg)
                issueNames.Add(needDlss ? "DLSS DLL" : (needMfg ? "MFG Unlocker (winmm.dll)" : (needFgDll ? "DLSS FG DLL" : (needFsr ? "FSR DLLs" : "XeSS DLLs"))));
            if (!hasGpuPref) issueNames.Add("High-Perf GPU");
            if (needNvHeap) issueNames.Add("NVIDIA Shader Heap");
            if (pfMissing || pfLowCommit) issueNames.Add("Windows Pagefile");
            if (lowDiskCrit || lowDiskSubopt) issueNames.Add("Low Disk Space");
            if (needsPreload) issueNames.Add("Compile Shaders");
            int issues = issueNames.Count;

            SetSetupStatusTag(_lblGameDirVal, !hasGame);
            SetSetupStatusTag(_lblUpscalerRuntimeState, needDlss || needFsr || needFgDll || needXess || needXessFg);
            SetSetupStatusTag(_lblMfgVal, needMfg ? (bool?)true : (hasMfg ? (bool?)false : null));
            SetSetupStatusTag(_lblGpuPrefVal, !hasGpuPref);
            SetSetupStatusTag(_lblNvHeapVal, _gpu.IsNvidia && _nvShaderHeapMb.HasValue ? (bool?)needNvHeap : null);
            SetSetupStatusTag(_lblPagefileVal, pfMissing || pfLowCommit);
            SetSetupStatusTag(_lblDiskVal, (lowDiskCrit || lowDiskSubopt) ? (bool?)true : (bool?)false);
            SetSetupStatusTag(_lblCacheVal, hasExe ? (bool?)needsPreload : null);

            if (_navSetup != null && _navSetup.BadgeCount != issues) { _navSetup.BadgeCount = issues; _navSetup.Invalidate(); }
            if (_lblSetupSummary != null)
                _lblSetupSummary.Text = issues == 0
                    ? "All recommended checks passed."
                    : string.Format("{0} setup item(s) need attention: {1}.", issues, string.Join(", ", issueNames));
            if (_btnFixAllSetup != null) _btnFixAllSetup.Enabled = issues > 0 && !_downloadingRuntimes;

            string tipText = issues == 0
                ? "All recommended setup checks passed."
                : "Needs attention:\n- " + string.Join("\n- ", issueNames) + "\n\nClick to open Setup.";
            if (_navSetup != null) _toolTip.SetToolTip(_navSetup, tipText);
            if (_lblReadinessPill != null)
            {
                _lblReadinessPill.Text = issues == 0
                    ? "\u25CF  Ready"
                    : string.Format("\u25CF  Setup ({0}): {1}{2}", issues, issueNames[0], issues > 1 ? " +" + (issues - 1) : "");
                _lblReadinessPill.Tag = issues == 0 ? "status_ok" : "status_warn";
                _lblReadinessPill.ForeColor = issues == 0 ? _pal.Ok : _pal.Warn;
                _toolTip.SetToolTip(_lblReadinessPill, tipText);
            }

            _missingAction = "";
            if (!hasGame) { _missingAction = "game"; _btnMissingFix.Text = "Select Game Folder"; }
            else if (needDlss) { _missingAction = "dlss"; _btnMissingFix.Text = "Download DLSS"; }
            else if (string.Equals(_cfg.Upscaler, "fsr", StringComparison.OrdinalIgnoreCase) && !hasFsr) { _missingAction = "fsr"; _btnMissingFix.Text = "Download FSR"; }
            else if (needXess || needXessFg) { _missingAction = "xess"; _btnMissingFix.Text = "Download XeSS"; }
            else if (needMfg) { _missingAction = "mfg_unlocker"; _btnMissingFix.Text = "Download MFG Unlocker"; }
            else if (needFgDll) { _missingAction = "dlss_fg"; _btnMissingFix.Text = "Download DLSS FG"; }
            else if (fgBack == "fsr" && !hasFsr) { _missingAction = "fsr"; _btnMissingFix.Text = "Download FSR"; }
            else if (pfMissing) { _missingAction = "pagefile_missing"; _btnMissingFix.Text = "Fix Pagefile"; }
            else if (needNvHeap) { _missingAction = "nv_heap"; _btnMissingFix.Text = "Fix Shader Heap"; }
            else if (pfLowCommit) { _missingAction = "pagefile_low"; _btnMissingFix.Text = "Fix Pagefile"; }
            else if (!hasGpuPref) { _missingAction = "gpu_pref"; _btnMissingFix.Text = "Set High-Perf GPU"; }
            else if (lowDiskCrit || lowDiskSubopt) { _missingAction = "disk_low"; _btnMissingFix.Text = "Clean Disk Space"; }
            else if (needsPreload) { _missingAction = "preload"; }

            bool busy = _downloadingRuntimes || (_activeProc != null && !_activeProc.HasExited);
            _btnMissingFix.Visible = !busy && !string.IsNullOrEmpty(_missingAction) && _missingAction != "preload";

            if (busy) return;
            if (!hasExe) _lblHeroStatus.Text = "Missing " + (isLegacyBin ? @"bin\legacy\larp-legacy.exe" : @"bin\larp.exe") + " — copy bin\\ from your AMER/Daru package into " + _larpRoot;
            else if (!hasMeshemu) _lblHeroStatus.Text = "Missing bin\\legacy\\meshemu\\d3d12.dll for Legacy GPU mode.";
            else if (_missingAction == "game") _lblHeroStatus.Text = "Select your GTA VI game folder to get started.";
            else if (_missingAction == "dlss") _lblHeroStatus.Text = "DLSS files are missing \u2014 click Download DLSS.";
            else if (_missingAction == "fsr") _lblHeroStatus.Text = "FSR files are missing \u2014 click Download FSR.";
            else if (_missingAction == "xess") _lblHeroStatus.Text = "XeSS files are missing \u2014 click Download XeSS.";
            else if (_missingAction == "mfg_unlocker") _lblHeroStatus.Text = "RTX 30/20 DLSS MFG needs MFG Unlocker \u2014 click Download MFG Unlocker.";
            else if (_missingAction == "dlss_fg") _lblHeroStatus.Text = "Frame Gen files are missing \u2014 click " + _btnMissingFix.Text + ".";
            else if (_missingAction == "pagefile_missing" || _missingAction == "pagefile_low") _lblHeroStatus.Text = pfHeroMsg;
            else if (_missingAction == "nv_heap") _lblHeroStatus.Text = "NVIDIA Shader Cache limit is too low (512 MB) \u2014 click Fix Shader Heap.";
            else if (_missingAction == "gpu_pref") _lblHeroStatus.Text = "High-Performance GPU is not set yet \u2014 click Set High-Perf GPU.";
            else if (_missingAction == "disk_low")
                _lblHeroStatus.Text = lowDiskCrit
                    ? string.Format(CultureInfo.InvariantCulture, "Disk {0} is low ({1:F1} GB free). Free 10+ GB to enable streaming cache.", rootDriveLabel, freeDiskExact)
                    : string.Format(CultureInfo.InvariantCulture, "Disk {0} is tight ({1:F1} GB free). Free 10+ GB for smoother streaming.", rootDriveLabel, freeDiskExact);
            else if (_missingAction == "preload")
                _lblHeroStatus.Text = warmCache
                    ? "New update detected \u2014 click Fast Compile Shaders before playing."
                    : "Shaders are not compiled yet \u2014 click Fast Compile Shaders before playing.";
            else _lblHeroStatus.Text = _importedSaveNotice;
        }

        private void SyncDiskWatchTimer(bool needWatch)
        {
            if (!needWatch) { StopDiskWatchTimer(); return; }
            if (_diskWatchTimer != null) return;
            _diskWatchTimer = new System.Windows.Forms.Timer { Interval = 2500 };
            _diskWatchTimer.Tick += (s, e) =>
            {
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    if (GetFreeDiskGb(_larpRoot) != _lastCheckedFreeDiskGb) RefreshReadiness();
                }
                catch { }
            };
            _diskWatchTimer.Start();
        }

        private void StopDiskWatchTimer()
        {
            if (_diskWatchTimer == null) return;
            try { _diskWatchTimer.Stop(); _diskWatchTimer.Dispose(); } catch { }
            _diskWatchTimer = null;
        }

        private void FixAllRecommendedSetup()
        {
            if (_downloadingRuntimes) return;
            string larpExe = Path.Combine(_larpRoot, @"bin\larp.exe");
            string legacyExe = Path.Combine(_larpRoot, @"bin\legacy\larp-legacy.exe");
            bool hasGame = !string.IsNullOrEmpty(_gameDir) && File.Exists(Path.Combine(_gameDir, "game_scarlett_master.exe"));
            if (!hasGame) { BrowseGameFolder(); return; }
            if (File.Exists(larpExe) && !HasHighPerfGpuPref(larpExe)) EnsureHighPerfGpuSilent(larpExe);
            if (File.Exists(legacyExe) && !HasHighPerfGpuPref(legacyExe)) EnsureHighPerfGpuSilent(legacyExe);
            if (_gpu.IsNvidia && _nvShaderHeapMb.HasValue && _nvShaderHeapMb.Value < 1024) ApplyNvShaderHeap();
            bool pfMissing, pfLowCommit; long a, b, c; string d, eMsg;
            QueryPagefileStatus(out pfMissing, out pfLowCommit, out a, out b, out c, out d, out eMsg);
            if (pfMissing || pfLowCommit) ApplyPagefileFix();
            RefreshReadiness();
            if (_missingAction == "dlss" || _missingAction == "dlss_fg" || _missingAction == "mfg_unlocker" || _missingAction == "fsr" || _missingAction == "xess" || _missingAction == "disk_low") HandleMissingFixClick();
        }

        private void HandleMissingFixClick()
        {
            if (_missingAction == "game") { BrowseGameFolder(); return; }
            if (_missingAction == "dlss") { PromptAndDownloadDlss(); return; }
            if (_missingAction == "mfg_unlocker") { StartRuntimeDownload(!HasDlssCore(), !HasDlssFg() || !HasStreamline(), false, false, true); return; }
            if (_missingAction == "dlss_fg") { StartRuntimeDownload(!HasDlssCore(), true, false, false, EffectiveFgBackend() == "dlss-mfg" && NeedsExternalMfg() && !HasExternalMfgDll()); return; }
            if (_missingAction == "fsr") { StartRuntimeDownload(false, false, true, false); return; }
            if (_missingAction == "xess") { StartRuntimeDownload(false, false, false, true); return; }
            if (_missingAction == "nv_heap") { ApplyNvShaderHeap(); return; }
            if (_missingAction == "pagefile_missing" || _missingAction == "pagefile_low") { ApplyPagefileFix(); return; }
            if (_missingAction == "gpu_pref") { ApplyWindowsHighPerfGpuPref(); return; }
            if (_missingAction == "disk_low") { OpenDiskCleanupHelper(); return; }
            if (_missingAction == "preload") { LaunchGame(true); return; }
        }

        private void OpenDiskCleanupHelper()
        {
            try
            {
                string rootDrive = Path.GetPathRoot(Path.GetFullPath(_larpRoot));
                string driveLetter = (!string.IsNullOrEmpty(rootDrive) && char.IsLetter(rootDrive[0]))
                    ? rootDrive[0].ToString() : "C";
                Process.Start(new ProcessStartInfo("cleanmgr.exe", "/d " + driveLetter) { UseShellExecute = true });
            }
            catch
            {
                try { Process.Start("explorer.exe", Path.GetPathRoot(Path.GetFullPath(_larpRoot))); } catch { }
            }
        }

        private void PromptAndDownloadDlss()
        {
            if (_downloadingRuntimes) return;
            bool needFg = !HasDlssFg() || !HasStreamline();
            if (!needFg) { StartRuntimeDownload(true, false, false); return; }
            DialogResult dr = MessageBox.Show(
                "Include NVIDIA DLSS Frame Generation (Streamline SDK 2.14.16)?\n\n" +
                "Yes = DLSS + Frame Generation (~319 MB total)\n" +
                "No = DLSS Upscaler only (~56 MB)",
                "Daru — Download DLSS",
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);
            if (dr == DialogResult.Cancel) return;
            StartRuntimeDownload(true, dr == DialogResult.Yes, false, false, dr == DialogResult.Yes && NeedsExternalMfg() && !HasExternalMfgDll());
        }

        private void RefreshGtxPageUi()
        {
            if (_pageGtx == null) return;
            GtxCardSpec spec = FindGtxCard(_cfg.GtxCard);
            _cfg.GtxCard = spec.Name;
            foreach (var kv in _gtxCardButtons)
            {
                bool sel = string.Equals(kv.Key, spec.Name, StringComparison.OrdinalIgnoreCase);
                kv.Value.Primary = sel;
                kv.Value.Invalidate();
            }
            bool prevLoad = _loadingUi;
            _loadingUi = true;
            try
            {
                if (_tgGtxEnable != null) _tgGtxEnable.Checked = _cfg.GtxMode;
                if (_qGtxMode != null) _qGtxMode.Checked = _cfg.GtxMode;
                if (_segGtxVram != null) _segGtxVram.SelectedValue = _cfg.GtxVram;
            }
            finally { _loadingUi = prevLoad; }
            if (_lblGtxRuntimeStatus != null)
            {
                _lblGtxRuntimeStatus.Text = string.Format("Detected: {0}  |  Active Runtime: {1}",
                    _gpu.Name,
                    _cfg.GtxMode ? @"bin\legacy\larp-legacy.exe (GTX Mode ON)" : @"bin\larp.exe (Default)");
            }
            if (_lblGtxApplySummary != null)
            {
                string scaleTxt = _cfg.GtxVram == "4 GB" ? "0.58 (1280x720)" : (_cfg.GtxVram == "6 GB" ? "0.667 (1280x720)" : "0.667 (1600x900)");
                string texTxt = _cfg.GtxVram == "4 GB" ? "texture_detail = 1 level down" : "texture_detail = full";
                _lblGtxApplySummary.Text = string.Format(
                    "Selected: {0} ({1})  |  VRAM: {2}\n" +
                    "Runtime: bin\\legacy\\larp-legacy.exe{3}  |  Upscaler: FSR ({4})  |  {5}, RT OFF + Ambient",
                    spec.Name, spec.ModeNote, _cfg.GtxVram,
                    spec.RequiresMeshEmu ? " + meshemu d3d12.dll" : "",
                    scaleTxt, texTxt);
            }
        }

        private void ApplyGtxToggle(bool enabled)
        {
            if (enabled)
            {
                ApplyGtxSettings(_cfg.GtxCard, _cfg.GtxVram, false);
                return;
            }
            _loadingUi = true;
            try
            {
                _cfg.GtxMode = false;
                if (_cfg.GpuMode.StartsWith("No-RT", StringComparison.OrdinalIgnoreCase) || _cfg.GpuMode.StartsWith("Legacy", StringComparison.OrdinalIgnoreCase))
                    _cfg.GpuMode = "Auto";
                if (_gpu.IsNvidia && !_gpu.IsGtx16 && !_gpu.IsLegacyNoMesh)
                {
                    _cfg.RayTracing = true;
                    if (string.Equals(_cfg.Upscaler, "fsr", StringComparison.OrdinalIgnoreCase))
                        _cfg.Upscaler = "dlss";
                }
                if (_qGtxMode != null) _qGtxMode.Checked = false;
                if (_tgGtxEnable != null) _tgGtxEnable.Checked = false;
                if (_qGpuMode != null) _qGpuMode.SelectedValue = _cfg.GpuMode;
                if (_ddGpuMode != null) _ddGpuMode.SelectedValue = _cfg.GpuMode;
                if (_qUpscaler != null) _qUpscaler.SelectedValue = _cfg.Upscaler;
                if (_segUpscaler != null) _segUpscaler.SelectedValue = _cfg.Upscaler;
                SyncRtControls();
                RefreshGpuTileDesc();
                RefreshGtxPageUi();
            }
            finally { _loadingUi = false; }
            SaveConfigSilent();
            RefreshReadiness();
        }

        private void ApplyGtxSettings(string cardName, string vramTier, bool showPopup)
        {
            GtxCardSpec spec = FindGtxCard(cardName);
            string vram = (vramTier == "6 GB" || vramTier == "8 GB+") ? vramTier : "4 GB";
            _loadingUi = true;
            try
            {
                _cfg.GtxMode = true;
                _cfg.GtxCard = spec.Name;
                _cfg.GtxVram = vram;
                _cfg.GpuMode = spec.RequiresMeshEmu ? "Legacy (GTX 10xx)" : "No-RT (GTX 16xx)";
                _cfg.RayTracing = false;
                _cfg.Console = "series-s";
                _cfg.StreamBudget = "Auto";
                _cfg.Upscaler = "fsr";
                _cfg.DlssPreset = "Default";
                _cfg.FpsCap = "60";
                _cfg.ForceAf = "8";
                _cfg.Sharpening = "0.4";
                _cfg.FrameGen = "2x";
                _cfg.FrameGenerator = "fsr";
                _cfg.LowLatencyFg = true;
                _cfg.Sm86Enabled = false;
                _cfg.Reflex = "off";
                _cfg.NoTearing = false;

                if (vram == "4 GB")
                {
                    _cfg.VramMode = "4 GB"; _cfg.Optimize4GbVram = true; _cfg.Optimize6GbVram = false;
                    _cfg.Resolution = "1280x720"; _cfg.UpscalerScale = "0.58";
                }
                else if (vram == "6 GB")
                {
                    _cfg.VramMode = "6 GB"; _cfg.Optimize4GbVram = false; _cfg.Optimize6GbVram = true;
                    _cfg.Resolution = "1280x720"; _cfg.UpscalerScale = "0.667";
                }
                else
                {
                    _cfg.VramMode = "Off"; _cfg.Optimize4GbVram = false; _cfg.Optimize6GbVram = false;
                    _cfg.Resolution = (_nativeRes.Width >= 1600 && _nativeRes.Height >= 900) ? "1600x900" : "1280x720";
                    _cfg.UpscalerScale = "0.667";
                }

                string iniPath = GameSettingsIni.GetPath(_larpRoot);
                Directory.CreateDirectory(Path.GetDirectoryName(iniPath));
                if (vram == "8 GB+")
                {
                    var kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    kv["texture_detail"] = "full";
                    kv["object_detail_distance"] = "0.75";
                    kv["grass_lod"] = "0.75";
                    kv["motion_blur"] = "off";
                    kv["directional_shadow_quality"] = "medium";
                    kv["local_shadow_quality"] = "medium";
                    kv["global_illumination_quality"] = "medium";
                    kv["volumetrics_quality"] = "low";
                    kv["bvh_quality"] = "low";
                    kv["rt_directional_shadows"] = "low";
                    kv["rt_local_shadows"] = "low";
                    kv["rt_lod_light_shadows"] = "off";
                    kv["rain_fix"] = _cfg.RainFix ? "on" : "off";
                    GameSettingsIni.Save(iniPath, kv);
                }
                else
                {
                    WriteVramRecommendedIni(iniPath, vram);
                }
                LoadIniRows();

                if (_qRes != null) _qRes.SelectedValue = _cfg.Resolution;
                if (_qUpscaler != null) _qUpscaler.SelectedValue = _cfg.Upscaler;
                if (_segUpscaler != null) _segUpscaler.SelectedValue = _cfg.Upscaler;
                if (_qScale != null) _qScale.SelectedValue = _cfg.UpscalerScale;
                if (_ddScale != null) _ddScale.SelectedValue = _cfg.UpscalerScale;
                if (_ddDlssPreset != null) _ddDlssPreset.SelectedValue = _cfg.DlssPreset;
                if (_qOpt4Gb != null) _qOpt4Gb.Checked = (_cfg.VramMode == "4 GB");
                if (_qOpt6Gb != null) _qOpt6Gb.Checked = (_cfg.VramMode == "6 GB");
                if (_tgOpt4Gb != null) _tgOpt4Gb.Checked = (_cfg.VramMode == "4 GB");
                if (_tgOpt6Gb != null) _tgOpt6Gb.Checked = (_cfg.VramMode == "6 GB");
                if (_qGtxMode != null) _qGtxMode.Checked = true;
                if (_tgGtxEnable != null) _tgGtxEnable.Checked = true;
                if (_qGpuMode != null) _qGpuMode.SelectedValue = _cfg.GpuMode;
                if (_ddGpuMode != null) _ddGpuMode.SelectedValue = _cfg.GpuMode;
                if (_qFps != null) _qFps.SelectedValue = _cfg.FpsCap;
                if (_qConsole != null) _qConsole.SelectedValue = "Series S";
                if (_segConsole != null) _segConsole.SelectedValue = _cfg.Console;
                if (_segForceAf != null) _segForceAf.SelectedValue = _cfg.ForceAf;
                if (_ddSharpening != null) _ddSharpening.SelectedValue = _cfg.Sharpening;
                if (_segReflex != null) _segReflex.SelectedValue = _cfg.Reflex;
                if (_qFg != null) _qFg.SelectedValue = _cfg.FrameGen;
                if (_ddFgGen != null) _ddFgGen.SelectedValue = _cfg.FrameGen;
                if (_qFgBackend != null) _qFgBackend.SelectedValue = _cfg.FrameGenerator;
                if (_ddFgBackend != null) _ddFgBackend.SelectedValue = _cfg.FrameGenerator;
                if (_ddStreamBudget != null) _ddStreamBudget.SelectedValue = _cfg.StreamBudget;
                SyncRtControls();
                RefreshGpuTileDesc();
                RefreshGtxPageUi();
            }
            finally { _loadingUi = false; }
            SaveConfigSilent();
            RefreshReadiness();
            if (showPopup)
            {
                MessageBox.Show(
                    string.Format("Applied GTX Mode for {0} ({1}):\n\n- Runtime: bin\\legacy\\larp-legacy.exe{2}\n- Upscaler: FSR (scale {3}), Resolution: {4}\n- RT OFF + Ambient stand-in lighting + tuned {1} settings.ini\n\nUncheck GTX anytime to switch back to default bin\\larp.exe.",
                        spec.Name, vram, spec.RequiresMeshEmu ? " + meshemu d3d12.dll" : "", _cfg.UpscalerScale, _cfg.Resolution),
                    "Daru — GTX Settings Applied", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void ApplyVramToggle(string tier, bool enabled)
        {
            string target = enabled ? tier : "Off";
            ApplyVramModeChange(target);
        }

        private void ApplyVramModeChange(string mode)
        {
            _loadingUi = true;
            try
            {
                _cfg.VramMode = LauncherConfig.NormalizeVramMode(mode);
                string newEff = EffectiveVramMode();
                _cfg.Optimize4GbVram = (newEff == "4 GB");
                _cfg.Optimize6GbVram = (newEff == "6 GB");
                if (newEff == "4 GB" || newEff == "936p" || newEff == "6 GB")
                {
                    bool is4 = (newEff == "4 GB");
                    bool is936 = (newEff == "936p");
                    _cfg.Console = "series-s";
                    _cfg.StreamBudget = "Auto"; // Never force a hard low stream budget (avoids polygon NPCs/streets).
                    if (is4 || is936)
                        _cfg.UpscalerScale = "0.50";
                    else
                    {
                        double sc = ParseScale(_cfg.UpscalerScale);
                        if (sc <= 0.0 || sc > 0.6671) _cfg.UpscalerScale = "0.667";
                    }
                    _cfg.FpsCap = "60";
                    _cfg.ForceAf = "8";
                    _cfg.Sharpening = is936 ? "off" : "0.4";
                    if (!_cfg.GtxMode && _gpu.IsNvidia && !string.Equals(_cfg.Upscaler, "off", StringComparison.OrdinalIgnoreCase))
                    {
                        _cfg.DlssPreset = (is4 || is936) ? "L" : "K";
                        _cfg.Reflex = "boost";
                    }
                    _cfg.FrameGen = "2x";
                    _cfg.FrameGenerator = _cfg.GtxMode ? "fsr" : "xess";
                    _cfg.NoTearing = false;
                    if (_cfg.GtxMode) _cfg.GtxVram = is936 ? "4 GB" : newEff;

                    string iniPath = GameSettingsIni.GetPath(_larpRoot);
                    if (File.Exists(iniPath))
                    {
                        WriteVramRecommendedIni(iniPath, newEff);
                        LoadIniRows();
                    }
                }
                if (_qOpt4Gb != null) _qOpt4Gb.Checked = (newEff == "4 GB");
                if (_qOpt6Gb != null) _qOpt6Gb.Checked = (newEff == "6 GB");
                if (_tgOpt4Gb != null) _tgOpt4Gb.Checked = (newEff == "4 GB");
                if (_tgOpt6Gb != null) _tgOpt6Gb.Checked = (newEff == "6 GB");
                if (_qFps != null) _qFps.SelectedValue = _cfg.FpsCap;
                if (_qConsole != null) _qConsole.SelectedValue = string.Equals(_cfg.Console, "series-x", StringComparison.OrdinalIgnoreCase) ? "Series X" : "Series S";
                if (_segConsole != null) _segConsole.SelectedValue = _cfg.Console;
                if (_segForceAf != null) _segForceAf.SelectedValue = _cfg.ForceAf;
                if (_ddSharpening != null) _ddSharpening.SelectedValue = _cfg.Sharpening;
                if (_ddDlssPreset != null) _ddDlssPreset.SelectedValue = _cfg.DlssPreset;
                if (_segReflex != null) _segReflex.SelectedValue = _cfg.Reflex;
                if (_qFg != null) _qFg.SelectedValue = _cfg.FrameGen;
                if (_ddFgGen != null) _ddFgGen.SelectedValue = _cfg.FrameGen;
                if (_qFgBackend != null) _qFgBackend.SelectedValue = _cfg.FrameGenerator;
                if (_ddFgBackend != null) _ddFgBackend.SelectedValue = _cfg.FrameGenerator;
                if (_ddStreamBudget != null) _ddStreamBudget.SelectedValue = _cfg.StreamBudget;
                if (_qScale != null) _qScale.SelectedValue = _cfg.UpscalerScale;
                if (_ddScale != null) _ddScale.SelectedValue = _cfg.UpscalerScale;
                SyncRtControls();
                RefreshGpuTileDesc();
                RefreshGtxPageUi();
            }
            finally { _loadingUi = false; }
            SaveConfigSilent();
            RefreshReadiness();
        }

        private static void WriteVramRecommendedIni(string iniPath, string tier)
        {
            bool is4 = string.Equals(tier, "4 GB", StringComparison.OrdinalIgnoreCase);
            bool is936 = string.Equals(tier, "936p", StringComparison.OrdinalIgnoreCase);
            Directory.CreateDirectory(Path.GetDirectoryName(iniPath));
            var kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (is936)
            {
                // Matches AMER_v6.0.1_Cinematic_Pack/data-custom-936p/7952987A/settings.ini
                kv["texture_detail"] = "1 level down";
                kv["first_person"] = "off";
                kv["motion_blur"] = "on";
                kv["depth_of_field"] = "on";
                kv["vignette"] = "on";
                kv["film_grain"] = "on";
                kv["chromatic_aberration"] = "off";
                kv["lens_flares"] = "on";
                kv["color_filter"] = "Off";
                kv["traffic_density"] = "75%";
                kv["crowd_density"] = "75%";
                kv["object_detail_distance"] = "0.5";
                kv["rt_local_shadows"] = "low";
                kv["rt_lod_light_shadows"] = "off";
                kv["bvh_quality"] = "low";
                kv["rt_directional_shadows"] = "low";
            }
            else if (is4)
            {
                // Matches DARU_720p_RTX2050_3050_Pack/data/7952987A/settings.ini
                kv["texture_detail"] = "1 level down";
                kv["crowd_density"] = "40%";
                kv["traffic_density"] = "40%";
                kv["rain_fix"] = "on";
                kv["motion_blur"] = "off";
                kv["grass_lod"] = "0.5";
                kv["rt_dynamic_shadows"] = "off";
                kv["rt_lod_light_shadows"] = "off";
                kv["rt_local_shadows"] = "low";
                kv["rt_directional_shadows"] = "low";
                kv["bvh_quality"] = "low";
                kv["directional_shadow_quality"] = "low";
                kv["local_shadow_quality"] = "low";
                kv["shadow_soft_shadows"] = "low";
                kv["shadow_alpha_shadow_quality"] = "low";
                kv["shadow_grass_shadows"] = "low";
                kv["shadow_long_shadows"] = "off";
                kv["shadow_particle_shadows"] = "off";
                kv["global_illumination_quality"] = "medium";
                kv["lighting_quality"] = "low";
                kv["volumetrics_quality"] = "low";
                kv["volumetrics_lighting_quality"] = "low";
                kv["subsurface_scatter_quality"] = "low";
                kv["ssro_sample_count"] = "1";
                kv["alpha_transmission"] = "low";
                kv["particle_quality"] = "low";
                kv["decal_quality"] = "low";
                kv["tree_quality"] = "low";
                kv["hair_simulation_quality"] = "low";
                kv["fur_display_quality"] = "low";
                kv["hair_gpu_memory_budget"] = "low";
                kv["reflection_quality"] = "low";
                kv["mirror_quality"] = "low";
                kv["water_quality"] = "low";
                kv["water_lighting_quality"] = "low";
                kv["water_reflection_ssr"] = "off";
                kv["water_reflection_res_x"] = "256";
                kv["water_reflection_res_y"] = "128";
                kv["water_simulation_quality"] = "low";
                kv["water_surface_wave_sim_quality"] = "low";
                kv["water_tessellation_quality"] = "low";
            }
            else
            {
                kv["texture_detail"] = "full";
                kv["object_detail_distance"] = "0.5";
                kv["grass_lod"] = "0.5";
                kv["motion_blur"] = "off";
                kv["directional_shadow_quality"] = "medium";
                kv["local_shadow_quality"] = "low";
                kv["global_illumination_quality"] = "medium";
                kv["volumetrics_quality"] = "low";
                kv["bvh_quality"] = "low";
                kv["rt_directional_shadows"] = "low";
                kv["rt_local_shadows"] = "low";
                kv["rt_lod_light_shadows"] = "off";
            }
            GameSettingsIni.Save(iniPath, kv);
        }

        private void ApplyVramPresetWithSummary(string tier)
        {
            bool is936 = string.Equals(tier, "936p", StringComparison.OrdinalIgnoreCase);
            string targetRes = is936 ? "1664x936" : "1280x720";
            _cfg.Resolution = targetRes;
            if (_qRes != null) _qRes.SelectedValue = targetRes;
            if (!_cfg.GtxMode && _gpu.IsNvidia && !_gpu.IsGtx16 && !_gpu.IsLegacyNoMesh) _cfg.Upscaler = "dlss";
            else _cfg.Upscaler = "fsr";
            if (_qUpscaler != null) _qUpscaler.SelectedValue = _cfg.Upscaler;
            if (_segUpscaler != null) _segUpscaler.SelectedValue = _cfg.Upscaler;
            ApplyVramModeChange(tier);
            string iniPath = GameSettingsIni.GetPath(_larpRoot);
            WriteVramRecommendedIni(iniPath, tier);
            LoadIniRows();
            string msg = is936
                ? "Applied 936p Cinematic preset (higher sharpness & filmic look):\n\n" +
                  "- 1664x936, Series S, DLSS 0.50 Preset L, Sharp 0, AF 8x\n" +
                  "- XeSS FG 2x, FG_TURN_RESET=8, Reflex Boost + REFLEX_WITH_XEFG=1, Cap 60\n" +
                  "- texture_detail = 1 level down, crowd/traffic = 75%, object_detail = 0.5\n" +
                  "- Cinematic FX: motion blur, DoF, vignette, film grain, lens flares ON\n" +
                  "- Env: TIER_A_TUNE=1, UI_HALF=1, VOL_RAYMARCH_LOW=1, SUN_ATLAS=1024"
                : string.Equals(tier, "4 GB", StringComparison.OrdinalIgnoreCase)
                ? "Applied 4 GB VRAM preset (DARU 720p Universal RTX 2050/3050 Pack):\n\n" +
                  "- 1280x720, Series S, Stream Budget Auto, auto dstorage cache (up to 12 GB)\n" +
                  "- DLSS Preset L (scale 0.50), Sharpening 0.4, AF 8x\n" +
                  "- XeSS FG 2x, FG_TURN_RESET=8, Reflex Boost + REFLEX_WITH_XEFG=1, Cap 60\n" +
                  "- texture_detail = 1 level down, motion blur off, grass_lod = 0.5\n" +
                  "- Low RT/shadows/volumetrics/water/lighting/hair; GI = medium\n" +
                  "- Env: TIER_A_TUNE=1, UI_HALF=1, VOL_RAYMARCH_LOW=1, SUN_ATLAS=1024"
                : "Applied tuned 6 GB VRAM preset (from RTX 3050 6 GB logs):\n\n" +
                  "- 1280x720, Series S, Stream Budget Auto\n" +
                  "- DLSS Preset K (scale 0.667), Sharpening 0.4, AF 8x\n" +
                  "- XeSS FG 2x, Reflex Boost, FPS Cap 60, no_tearing = 0\n" +
                  "- texture_detail = full, object/grass = 0.5, motion blur off\n" +
                  "- Sun shadows & GI = medium; local/volumetrics/BVH/RT shadows = low";
            MessageBox.Show(msg, "Daru \u2014 " + tier + " Preset Applied", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ShowPagefileGuide()
        {
            DialogResult dr = MessageBox.Show(
                "How to set Virtual Memory (Pagefile) manually on Windows:\n\n" +
                "1. Press the Windows key and search: View advanced system settings\n" +
                "2. Under Performance, click Settings... -> Advanced tab -> Change...\n" +
                "3. Uncheck 'Automatically manage paging file size for all drives'\n" +
                "4. Select the SSD drive with the most free space\n" +
                "5. Choose Custom size:\n" +
                "   - Initial size (MB): 50000  (50 GB)\n" +
                "   - Maximum size (MB): 60000  (60 GB)\n" +
                "6. Click Set -> OK -> OK, then RESTART your PC.\n\n" +
                "Open 'System Properties -> Advanced' now?",
                "Daru — Pagefile Guide (50-60 GB SSD)",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);
            if (dr == DialogResult.Yes)
            {
                try { Process.Start("SystemPropertiesAdvanced.exe"); } catch { }
            }
        }

        private void ShowSaveImportGuide()
        {
            MessageBox.Show(
                "How to import saves from AMER or VODKA Launcher:\n\n" +
                "AMER Launcher:\n" +
                "  Pick your AMER folder (or AMER\\data\\7952987A\\saves).\n\n" +
                "VODKA Launcher:\n" +
                "  1. Press Win+R and open: %APPDATA%\\app.skuza.vodka\n" +
                "     (or check %LOCALAPPDATA%\\app.skuza.vodka / your VODKA folder)\n" +
                "  2. Find the 7952987A\\saves folder (or saves inside data\\).\n" +
                "  3. Click 'Import Saves...' and select that folder.\n\n" +
                "Daru automatically backs up any existing saves inside Daru\\data\\7952987A\\ before copying.",
                "Daru — Import Saves Guide (AMER / VODKA)",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        private void ImportOrExplainReflex2()
        {
            string dstDir = Path.Combine(_larpRoot, @"bin\streamline");
            string dstDll = Path.Combine(dstDir, "nvngx_latewarp.dll");
            DialogResult dr = MessageBox.Show(
                "NVIDIA Reflex 2 (Frame Warp / nvngx_latewarp.dll):\n\n" +
                "- Standard Reflex (sl.reflex.dll) is downloadable via the 'Reflex' button.\n" +
                "- Reflex 2 (nvngx_latewarp.dll) is NOT publicly hosted by NVIDIA for direct download.\n" +
                "- If you already have nvngx_latewarp.dll (e.g., from a game that ships Reflex 2 like THE FINALS), click Yes to import it into bin\\streamline\\.\n" +
                "- Note: larp.exe does not yet invoke Frame Warp (tracked in AMER issues #52 / #38), so standard Reflex (on/boost) is what runs right now.\n\n" +
                "Status: " + (File.Exists(dstDll) ? "INSTALLED" : "NOT INSTALLED") + "\n\n" +
                "Yes = Browse for nvngx_latewarp.dll\nNo = Close",
                "Daru — NVIDIA Reflex 2 (Latewarp)",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);
            if (dr != DialogResult.Yes) return;
            using (OpenFileDialog ofd = new OpenFileDialog { Filter = "nvngx_latewarp.dll|nvngx_latewarp.dll|DLL files (*.dll)|*.dll", Title = "Select nvngx_latewarp.dll" })
            {
                if (ofd.ShowDialog() != DialogResult.OK) return;
                try
                {
                    Directory.CreateDirectory(dstDir);
                    File.Copy(ofd.FileName, dstDll, true);
                    _cfg.Reflex2 = true;
                    if (_tgReflex2 != null) { _loadingUi = true; _tgReflex2.Checked = true; _loadingUi = false; }
                    SaveConfigSilent();
                    MessageBox.Show("Imported nvngx_latewarp.dll into bin\\streamline\\.\nStandard Reflex remains active until larp.exe adds Frame Warp hooks.", "Daru — Reflex 2", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Failed to import nvngx_latewarp.dll:\n" + ex.Message, "Daru — Reflex 2", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void ShowWelcomeGuide()
        {
            using (Form dlg = new Form())
            {
                dlg.Text = "Welcome to Daru Launcher v" + AppVersion;
                dlg.StartPosition = FormStartPosition.CenterParent;
                dlg.FormBorderStyle = FormBorderStyle.FixedDialog;
                dlg.MaximizeBox = false;
                dlg.MinimizeBox = false;
                dlg.ShowInTaskbar = false;
                dlg.ClientSize = Z(560, 456);
                dlg.BackColor = _pal.Bg;
                dlg.ForeColor = _pal.Fg;
                dlg.Font = new Font("Segoe UI", 9.0f);
                try { dlg.Icon = Icon; } catch { }
                dlg.HandleCreated += (s, e) => NativeApi.SetTitleBarTheme(dlg.Handle, _pal.IsDark);

                Panel accentTop = new Panel { Dock = DockStyle.Top, Height = Math.Max(3, S(3)) };
                accentTop.Paint += (s, e) =>
                {
                    using (LinearGradientBrush br = new LinearGradientBrush(
                        new Point(0, 0), new Point(Math.Max(1, accentTop.Width), 0),
                        _pal.Accent, _pal.AccentDark))
                        e.Graphics.FillRectangle(br, 0, 0, accentTop.Width, accentTop.Height);
                };

                Label lblHead = new Label
                {
                    Text = "Daru Launcher \u2014 Quick Start Guide",
                    UseMnemonic = false,
                    Location = P(24, 20),
                    Size = Z(512, 28),
                    Font = new Font("Segoe UI", 13.5f, FontStyle.Bold),
                    ForeColor = _pal.Fg
                };

                Label lblSub = new Label
                {
                    Text = "Built for 4 GB & 6 GB VRAM GPUs to run stutter-free at strong FPS.",
                    UseMnemonic = false,
                    Location = P(24, 50),
                    Size = Z(512, 20),
                    Font = new Font("Segoe UI", 8.8f),
                    ForeColor = _pal.Ok
                };

                Panel body = new Panel { Location = P(24, 82), Size = Z(512, 294), BackColor = _pal.BgElevated };
                body.Paint += (s, e) =>
                {
                    using (Pen bp = new Pen(_pal.Border, 1f))
                        e.Graphics.DrawRectangle(bp, 0, 0, body.Width - 1, body.Height - 1);
                };

                Label lblText = new Label
                {
                    UseMnemonic = false,
                    Location = P(16, 14),
                    Size = Z(480, 266),
                    ForeColor = _pal.Fg,
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI", 9.0f),
                    Text =
                        "1.  Why Daru Exists\r\n" +
                        "     Helps players who can't find the best settings on 4 GB or 6 GB VRAM GPUs\r\n" +
                        "     run GTA VI smooth, flicker-free, and stutter-free at great FPS.\r\n\r\n" +
                        "2.  Pick Your Preset (4 GB or 6 GB)\r\n" +
                        "     Just click 'Apply 4 GB' or 'Apply 6 GB' on Play, Setup, or Engine INI.\r\n" +
                        "     All tuned launcher and settings.ini values are applied automatically.\r\n\r\n" +
                        "3.  Complete the Setup Tab First\r\n" +
                        "     Set your Game Directory, High-Perf GPU, Pagefile (50000-60000 MB SSD),\r\n" +
                        "     and download Upscaler / Reflex DLLs. You can also import your saves\r\n" +
                        "     (AMER / VODKA) via Setup -> Import Saves... (auto-backups existing saves).\r\n\r\n" +
                        "4.  Always Compile Shaders Before Your First Launch\r\n" +
                        "     Click 'Fast Compile Shaders' first (~20-45 min once depending on CPU/RAM;\r\n" +
                        "     later launches take seconds). Old imported caches are disabled."
                };
                body.Controls.Add(lblText);

                CheckBox chkNever = new CheckBox
                {
                    Text = "Don't show this guide again",
                    Location = P(24, 398),
                    AutoSize = true,
                    Checked = _cfg.HideWelcomeGuide,
                    ForeColor = _pal.FgMuted,
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI", 8.8f)
                };

                AccentButton btnOk = new AccentButton("Got it", true) { Location = P(426, 392), Size = Z(110, 34), Pal = _pal };
                btnOk.Click += (s, e) => dlg.Close();

                dlg.KeyPreview = true;
                dlg.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Escape) { dlg.Close(); e.Handled = true; } };
                dlg.Controls.AddRange(new Control[] { accentTop, lblHead, lblSub, body, chkNever, btnOk });
                dlg.ShowDialog(this);

                if (chkNever.Checked != _cfg.HideWelcomeGuide)
                {
                    _cfg.HideWelcomeGuide = chkNever.Checked;
                    SaveConfigSilent();
                }
            }
        }

        private void SaveConfigSilent() { try { _cfg.Save(_configPath); } catch { } }

        // ====================================================================
        // Launch Engine (Silent Universal Best Practices Under the Hood)
        // ====================================================================
        private void LaunchGame(bool precompile, bool fastOnlyDrawn = true)
        {
            if (_downloadingRuntimes || (_activeProc != null && !_activeProc.HasExited)) return;

            string effMode = EffectiveGpuMode();
            bool isLegacyBin = UseLegacyBinary();
            string larpExe = Path.Combine(_larpRoot, isLegacyBin ? @"bin\legacy\larp-legacy.exe" : @"bin\larp.exe");
            if (!File.Exists(larpExe)) { MessageBox.Show((isLegacyBin ? @"bin\legacy\larp-legacy.exe (GTX Mode)" : @"bin\larp.exe") + " not found in " + _larpRoot + (isLegacyBin ? "\n\nUncheck GTX Mode to use default bin\\larp.exe." : ""), "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error); return; }

            string legacyDir = Path.Combine(_larpRoot, @"bin\legacy");
            string legacyD3d12 = Path.Combine(legacyDir, "d3d12.dll");
            if (effMode == "Legacy")
            {
                string meshProxy = Path.Combine(legacyDir, @"meshemu\d3d12.dll");
                if (!File.Exists(meshProxy))
                {
                    MessageBox.Show("Legacy GPU mode requires bin\\legacy\\meshemu\\d3d12.dll, which was not found.", "Daru — Legacy GPU Mode", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
                try { File.Copy(meshProxy, legacyD3d12, true); }
                catch (Exception ex)
                {
                    MessageBox.Show("Failed to activate mesh-shader proxy bin\\legacy\\d3d12.dll:\n" + ex.Message, "Daru — Legacy GPU Mode", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }
            }
            else if (effMode == "No-RT")
            {
                if (File.Exists(legacyD3d12))
                {
                    try { File.Delete(legacyD3d12); }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Failed to clear bin\\legacy\\d3d12.dll for No-RT GPU mode:\n" + ex.Message, "Daru — No-RT GPU Mode", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                }
            }

            string gameExe = string.IsNullOrEmpty(_gameDir) ? "" : Path.Combine(_gameDir, "game_scarlett_master.exe");
            if (!File.Exists(gameExe)) { BrowseGameFolder(); return; }

            RefreshReadiness();
            if (!precompile && (_missingAction == "dlss" || _missingAction == "fsr" || _missingAction == "dlss_fg" || _missingAction == "xess"))
            {
                string missingVendor = _missingAction == "fsr" ? "AMD FSR" : (_missingAction == "xess" ? "Intel XeSS" : "NVIDIA DLSS");
                DialogResult dr = MessageBox.Show(
                    "Required " + missingVendor + " DLLs are missing in bin\\.\n" +
                    "Download official SHA-256 verified DLLs now?\n\n" +
                    "Yes = Download now\nNo = Launch anyway",
                    "Daru Launcher",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Warning);
                if (dr == DialogResult.Cancel) return;
                if (dr == DialogResult.Yes) { HandleMissingFixClick(); return; }
            }
            else if (!precompile && _missingAction == "nv_heap")
            {
                DialogResult dr = MessageBox.Show(
                    "NVIDIA Shader Heap is at the 512 MiB driver default, which can cause 0x887A0005 Device Lost crashes.\n" +
                    "Raise it for Daru now (1 Admin UAC prompt)?\n\n" +
                    "Yes = Fix now\nNo = Launch anyway",
                    "Daru — NVIDIA Shader Heap",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Warning);
                if (dr == DialogResult.Cancel) return;
                if (dr == DialogResult.Yes) { ApplyNvShaderHeap(); }
            }

            // Standalone so missing pagefile / old driver warnings are never masked by _missingAction priority.
            if (!precompile)
            {
                bool pfMiss, pfLow; long pfPhys, pfCommit, pfSize; string pfSum, pfMsg;
                QueryPagefileStatus(out pfMiss, out pfLow, out pfPhys, out pfCommit, out pfSize, out pfSum, out pfMsg);
                if ((pfMiss || (pfLow && pfPhys <= 13312)) && (pfMiss || !_pagefilePrompted))
                {
                    _pagefilePrompted = true;
                    DialogResult dr = MessageBox.Show(
                        (pfMiss
                            ? "No Windows Paging File is active. Daru needs virtual memory commit headroom and will crash or freeze without a pagefile.\n\n"
                            : string.Format("Your PC has {0:F1} GB RAM and a {1:F1} GB Windows commit limit. Low commit headroom (< 28 GB) can cause shader-compile stalls or OOM.\n\n", pfPhys / 1024.0, pfCommit / 1024.0)) +
                        "Configure a 24–32 GB Windows Paging File now (1 Admin UAC prompt; restart required afterwards)?\n\n" +
                        "Yes = Fix Pagefile\nNo = Launch anyway",
                        "Daru — Windows Paging File",
                        MessageBoxButtons.YesNoCancel,
                        MessageBoxIcon.Warning);
                    if (dr == DialogResult.Cancel) return;
                    if (dr == DialogResult.Yes) { ApplyPagefileFix(); }
                }

                if (!_driverWarned && _gpu.IsNvidia && (_cfg.Sm86Enabled || string.Equals(_cfg.Upscaler, "dlss", StringComparison.OrdinalIgnoreCase) || string.Equals(_cfg.FrameGenerator, "dlss", StringComparison.OrdinalIgnoreCase)))
                {
                    int nvMajor; string nvDisp;
                    if (NativeApi.QueryNvidiaDriverVersion(out nvMajor, out nvDisp) && nvMajor > 0 && nvMajor < 580)
                    {
                        _driverWarned = true;
                        string sm86Note = _cfg.Sm86Enabled ? " (SM86 Frame Gen especially requires newer drivers)" : "";
                        DialogResult drDrv = MessageBox.Show(
                            "Your NVIDIA driver (" + nvDisp + ") is older than R580" + sm86Note + ".\n" +
                            "Older drivers can cause 0x8007000E / Device Lost crashes or broken Frame Gen.\n\n" +
                            "Update your NVIDIA driver to 580+ for best stability.\n\n" +
                            "Yes = Launch anyway\nNo = Cancel",
                            "Daru — Old NVIDIA Driver",
                            MessageBoxButtons.YesNo,
                            MessageBoxIcon.Warning);
                        if (drDrv != DialogResult.Yes) return;
                    }
                }
            }

            string cacheSubDir = isLegacyBin ? @"cache\legacy" : "cache";
            string srDir = Path.Combine(_larpRoot, isLegacyBin ? @"bin\legacy\shader-replace" : @"bin\shader-replace");
            InvalidateWarmManifestIfShaderReplaceChanged(srDir, cacheSubDir);
            bool needExePre = NeedsExePreload(larpExe, cacheSubDir);
            if (!precompile && (!HasWarmPipelineCache(cacheSubDir) || HasNeedsPreloadFlag(cacheSubDir) || needExePre))
            {
                DialogResult drShader = MessageBox.Show(
                    (needExePre
                        ? "A new update was detected \u2014 shaders should be compiled first.\n\n"
                        : "Shaders are not compiled yet.\n\n") +
                    "Playing without compiling can cause heavy stuttering.\n" +
                    "Run Fast Compile Shaders first (~20-45 min once depending on CPU/RAM; later launches take seconds).\n\n" +
                    "Yes = Fast Compile & Play (Recommended)\nNo = Ignore & Play anyway\nCancel = Back",
                    "Daru \u2014 Compile Shaders",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Warning);
                if (drShader == DialogResult.Cancel) return;
                if (drShader == DialogResult.Yes) { LaunchGame(true); if (_activeKind == "preload" && _activeProc != null) _playAfterPreload = true; return; }
            }

            if (!CheckFreeRamBeforeLaunch(precompile)) return;

            long freeGbPre = GetFreeDiskGb(_larpRoot);
            if (!precompile && freeGbPre < 6)
            {
                double freeExactPre = GetFreeDiskGbExact(_larpRoot);
                string rootDrive = Path.GetPathRoot(Path.GetFullPath(_larpRoot));
                DialogResult drDisk = MessageBox.Show(
                    string.Format(CultureInfo.InvariantCulture,
                        "Drive {0} only has {1:F1} GB free.\n\n" +
                        "Streaming cache is OFF, which can cause stuttering.\n" +
                        "Free up at least 10 GB for smooth gameplay.\n\n" +
                        "Yes = Play anyway\nNo = Clean Disk Space\nCancel = Back",
                        rootDrive, freeExactPre),
                    "Daru \u2014 Low Disk Space",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Warning);
                if (drDisk == DialogResult.No) { OpenDiskCleanupHelper(); return; }
                if (drDisk != DialogResult.Yes) return;
            }
            else if (!precompile && freeGbPre < 10 && !_diskSuboptPrompted)
            {
                _diskSuboptPrompted = true;
                double freeExactPre = GetFreeDiskGbExact(_larpRoot);
                string rootDrive = Path.GetPathRoot(Path.GetFullPath(_larpRoot));
                int capPre = ComputeDstorageCapGb(freeGbPre);
                DialogResult drDisk = MessageBox.Show(
                    string.Format(CultureInfo.InvariantCulture,
                        "Drive {0} only has {1:F1} GB free.\n\n" +
                        "Streaming cache is limited to {2} GB.\n" +
                        "Free up at least 10 GB for smoother city loading.\n\n" +
                        "Yes = Play anyway\nNo = Clean Disk Space\nCancel = Back",
                        rootDrive, freeExactPre, capPre),
                    "Daru \u2014 Low Disk Space",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Warning);
                if (drDisk == DialogResult.No) { OpenDiskCleanupHelper(); return; }
                if (drDisk != DialogResult.Yes) return;
            }

            foreach (string sub in new[] { cacheSubDir, cacheSubDir + @"\pipelines", "data", "logs", "mods" })
                Directory.CreateDirectory(Path.Combine(_larpRoot, sub));

            // Ensure High-Perf GPU preference silently for the selected binary (no Admin needed)
            EnsureHighPerfGpuSilent(larpExe);
            EnsurePipelineSeedAndSync(cacheSubDir);
            TrimDrawnPipelines(cacheSubDir);

            Dictionary<string, string> env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            List<string> args = new List<string>();
            string res = (_cfg.Resolution == "Auto" || string.IsNullOrEmpty(_cfg.Resolution))
                ? string.Format("{0}x{1}", _nativeRes.Width, _nativeRes.Height) : _cfg.Resolution;

            env["LARP_GAME_DIR"] = _gameDir;
            env["LARP_CACHE_DIR"] = Path.Combine(_larpRoot, cacheSubDir);
            env["LARP_DATA_DIR"] = Path.Combine(_larpRoot, "data");
            env["LARP_DLSS_PATH"] = Path.Combine(_larpRoot, @"bin\dlss");
            env["LARP_FSR_PATH"] = Path.Combine(_larpRoot, @"bin\fsr");
            env["LARP_STREAMLINE_DIR"] = Path.Combine(_larpRoot, @"bin\streamline");
            env["LARP_SDL_PATH"] = Path.Combine(_larpRoot, "bin");
            if (Directory.Exists(srDir)) env["LARP_SHADER_REPLACE"] = srDir;
            env["LARP_RESOLUTION"] = res;

            long freeGb = GetFreeDiskGb(_larpRoot);
            int dstorageCap = ComputeDstorageCapGb(freeGb);
            env["MIMALLOC_PURGE_DELAY"] = "10";
            env["LARP_DSTORAGE_CACHE_GB"] = dstorageCap.ToString(CultureInfo.InvariantCulture);
            env["LARP_DSTORAGE_WORKERS"] = Math.Max(2, Math.Min(4, _logicalCores / 3)).ToString(CultureInfo.InvariantCulture);
            env["LARP_DSTORAGE_STAGING_MB"] = "32";
            env["LARP_KEEP_WORLD_LOAD"] = "1";
            env["LARP_XMA_PRIORITY"] = "1";
            env["LARP_TITLE_WATCHDOG"] = "0";
            env["LARP_SEND_AS_PREPARED"] = "0";
            env["LARP_HOST_FLOAT"] = "1";
            env["LARP_DRIVER_CACHE_QUIET"] = "1";
            env["LARP_ASYNC_RESIDENT"] = "1";
            env["LARP_DEFER_BARRIERS"] = "0";
            env["LARP_THIN_EARLY_PRIORITY"] = "0";
            // Apply tuned Daru 4 GB / 6 GB / 936p runtime env + Rain Fix + Low-Latency FG toggle
            string effVram = EffectiveVramMode();
            bool is6Gb = (effVram == "6 GB");
            bool is4GbOr936 = (effVram == "4 GB" || effVram == "936p");
            env["LARP_RAIN_FIX"] = _cfg.RainFix ? "1" : "0";
            env["LARP_FG_FENCE_CAP"] = _cfg.LowLatencyFg ? "0" : "1";
            if (!string.IsNullOrWhiteSpace(_cfg.DisabledMods))
                env["LARP_MODS_DISABLED"] = _cfg.DisabledMods.Trim();

            if (is4GbOr936 || is6Gb)
            {
                env["LARP_PSO_LRU"] = "1";
                env["LARP_PSO_LRU_COLD_FRAMES"] = "5400";
                env["LARP_PSO_LRU_MAX_EVICT"] = "8";
                env["LARP_KEPT_MIPS_MB"] = is6Gb ? "64" : "16";
                env["LARP_TIER_A_TUNE"] = "1";
                env["LARP_UI_HALF"] = "1";
                env["LARP_FG_TURN_RESET"] = "8";
                env["LARP_VOL_RAYMARCH_LOW"] = is6Gb ? "0" : "1";
                env["LARP_SUN_ATLAS"] = is6Gb ? "1536" : "1024";
                if (is4GbOr936) env["LARP_REFLEX_WITH_XEFG"] = "1";
            }
            else
            {
                env["LARP_PSO_LRU"] = "0";
                env["LARP_UI_HALF"] = "0";
            }
            bool rrActive = _cfg.DlssRr && _gpu.IsNvidia && File.Exists(Path.Combine(_larpRoot, @"bin\dlss\nvngx_dlssd.dll")) && IsEffectiveRtOn();
            if (rrActive)
            {
                env["LARP_RR"] = "1";
                env["LARP_RR_PRESET"] = string.IsNullOrEmpty(_cfg.DlssRrPreset) ? "F" : _cfg.DlssRrPreset;
            }
            else
            {
                env["LARP_RR"] = "0";
            }
            try
            {
                var rrIni = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                rrIni["ray_reconstruction"] = rrActive ? "on" : "off";
                rrIni["rain_fix"] = _cfg.RainFix ? "on" : "off";
                if (rrActive) rrIni["rr_preset"] = env["LARP_RR_PRESET"];
                GameSettingsIni.Save(GameSettingsIni.GetPath(_larpRoot), rrIni);
            }
            catch { }
            if (_cfg.StrictTiledAlias) env["LARP_TILED_STRICT_ALIAS"] = "1";
            if (_cfg.HdrOutput) env["LARP_HDR"] = "1";
            if (_cfg.NoTearing) env["LARP_NO_TEARING"] = "1";
            if (_cfg.Trainer) env["LARP_TRAINER"] = "1";

            int af;
            if (int.TryParse(_cfg.ForceAf, out af) && af > 0) env["LARP_FORCE_AF"] = af.ToString(CultureInfo.InvariantCulture);

            env["LARP_PROMPTS"] = _cfg.Prompts;
            if (!string.IsNullOrEmpty(_cfg.ControlsMode)) env["LARP_CONTROLS"] = _cfg.ControlsMode;
            if (!string.IsNullOrEmpty(_cfg.MouseCamera)) env["LARP_MOUSE_CAMERA"] = _cfg.MouseCamera;
            if (_cfg.MapMouse == "wheel" || _cfg.MapMouse == "0") env["LARP_MAP_MOUSE"] = _cfg.MapMouse;
            if (!_cfg.DualSense) { env["LARP_DUALSENSE"] = "0"; env["LARP_DS_TRIGGERS"] = "0"; env["LARP_DS_HAPTICS"] = "0"; }
            else { env["LARP_DS_TRIGGERS"] = "1"; env["LARP_DS_HAPTICS"] = "1"; string sdlOff = Path.Combine(_larpRoot, @"bin\sdl-off"); try { Directory.CreateDirectory(sdlOff); string stray = Path.Combine(sdlOff, "SDL3.dll"); if (File.Exists(stray)) File.Delete(stray); } catch { } env["LARP_SDL_PATH"] = sdlOff; } // SDL3 found = SDL owns pads and the HID PlayStation reader (adaptive triggers, light bar) never runs (gameinput.rs:1085)

            env["LARP_DISPLAY_MODE"] = _cfg.DisplayMode;
            if (_cfg.DisplayMode == "borderless") env["LARP_BORDERLESS_EXACT"] = "1";
            env["LARP_UPSCALER"] = _cfg.Upscaler;
            env["LARP_XESS_PATH"] = Path.Combine(_larpRoot, @"bin\xess");
            env["LARP_DITTOSR_PATH"] = Path.Combine(_larpRoot, @"bin\dittosr");
            env["LARP_SHARPENING"] = _cfg.Sharpening == "off" ? "0" : _cfg.Sharpening;
            string effReflex = "off";
            if (_gpu.IsNvidia)
            {
                effReflex = string.Equals(_cfg.Reflex, "Auto", StringComparison.OrdinalIgnoreCase)
                    ? (_cfg.FrameGen != "off" ? "on" : "off")
                    : _cfg.Reflex;
            }
            env["LARP_REFLEX"] = effReflex;
            if (_cfg.Upscaler == "dlss" && _cfg.DlssPreset != "Default") env["LARP_DLSS_PRESET"] = _cfg.DlssPreset;
            if (_cfg.Upscaler != "off") env["LARP_UPSCALER_SCALE"] = _cfg.UpscalerScale;
            else if (_cfg.UpscalerScale != "1.00") env["LARP_RENDER_SCALE"] = _cfg.UpscalerScale;

            if (isLegacyBin)
            {
                env["LARP_ALLOW_NO_RT"] = "1";
                env["LARP_RT_MISS"] = "1";
                env["LARP_AMBIENT"] = "0.65";
                env["LARP_AMBIENT_MOST"] = "2.0";
                env["LARP_AMBIENT_CALM"] = "0.70";
                env["LARP_AMBIENT_ONCE"] = "0";
                env["LARP_AMBIENT_ASIDE"] = "1";
                env["LARP_RAYMISS_KEEP"] = "0";
                env["LARP_SKIP_PIPELINES"] = "f22a76fcb967ee59,b58eb3ca6ee46427,f607780aa8e502d0,3592426e3e9142d8,6d7fe7745ab9c6d8";
                env["LARP_AMBIENT_SPECULAR"] = "0.25,0";
                env["LARP_AMBIENT_SPECULAR_BOUND"] = "1";
                env["LARP_AMBIENT_REFLECTION"] = "0.35";
                env["LARP_AMBIENT_CHROMA_SCRUB"] = "1";
                env["LARP_AMBIENT_AIR"] = "0.8";
            }
            else if (!IsEffectiveRtOn())
            {
                env["LARP_ALLOW_NO_RT"] = "1";
            }

            env["LARP_FRAME_RATE"] = string.Equals(_cfg.FpsCap, "Uncap", StringComparison.OrdinalIgnoreCase) ? "240" : _cfg.FpsCap;
            env["LARP_FRAME_GENERATION"] = _cfg.FrameGen;
            if (_cfg.FrameGen != "off" && !precompile)
            {
                // SM86 M-INT8 + CUDA XeSS-FG branch FIRST so 3x never collides with MFG Unlocker (winmm.dll).
                bool useSm86 = _cfg.Sm86Enabled && _gpu.IsNvidia && !_gpu.IsGtx16 && HasSm86Files();
                if (useSm86)
                {
                    MirrorGenBToStreamline();
                    env["LARP_FRAME_GENERATOR"] = "dlss";
                    env["LARP_FG_BACKEND"] = "streamline";
                    env["LARP_XESS_FG"] = "0";
                    env["LARP_MFG_UNLOCKER"] = "0";
                    env["LARP_FG_TURN_RESET"] = "8";
                    env["LARP_PRESENT_QUEUE"] = "1";
                    if (effReflex == "off") env["LARP_REFLEX"] = "boost";
                }
                else
                {
                string fgBack = EffectiveFgBackend();
                env["LARP_FRAME_GENERATOR"] = fgBack;
                // Explicitly select FG backend so menu_style.ini cannot hijack XeSS/MVFG/FSR into Streamline.
                env["LARP_FG_BACKEND"] = (fgBack == "dlss" && _gpu.IsNvidia && _cfg.FrameGen == "2x") ? "streamline" : "ngx";
                // Dedicated present queue NVIDIA-only (prevents AMD/Intel stalls & white screens).
                env["LARP_PRESENT_QUEUE"] = _gpu.IsNvidia ? "1" : "0";
                if (fgBack == "mvfg") env["LARP_FG_TURN_RESET"] = "8";
                if (string.Equals(fgBack, "xess", StringComparison.OrdinalIgnoreCase))
                {
                    env["LARP_XESS_FG"] = _cfg.FrameGen.TrimEnd('x', 'X');
                    env["LARP_FG_TURN_RESET"] = "8";
                    env["LARP_MFG_UNLOCKER"] = (_cfg.FrameGen != "2x") ? "1" : "0";
                }
                if (_cfg.FrameGen != "2x" && (fgBack == "dlss" || fgBack == "dlss-mfg")) env["LARP_MFG_UNLOCKER"] = "1"; // mfg.rs only patches nvngx_dlssg
                if (fgBack == "dlss-mfg")
                {
                    // RTX 40/50: DLSS FG over NGX with larp's built-in unlocker (log: "ngx_mfg_gate patched").
                    // RTX 30/20: Universal MFG Unlocker (bin\mfg\winmm.dll) via Streamline; sync Streamline DLLs into bin\dlss\ to prevent 0xBAD00004.
                    env["LARP_FRAME_GENERATOR"] = "dlss";
                    env["LARP_MFG_UNLOCKER"] = "1";
                    env["LARP_FG_BACKEND"] = "ngx";
                    if (effReflex == "off") env["LARP_REFLEX"] = "on";
                    if (NeedsExternalMfg() && HasExternalMfgDll())
                    {
                        string slSrcDir = Path.Combine(_larpRoot, @"bin\streamline");
                        string dlssDir = Path.Combine(_larpRoot, @"bin\dlss");
                        string[] slDlls = new[] { "sl.interposer.dll", "sl.common.dll", "sl.dlss_g.dll", "sl.reflex.dll", "sl.pcl.dll" };
                        try
                        {
                            Directory.CreateDirectory(dlssDir);
                            foreach (string dll in slDlls)
                            {
                                string srcDll = Path.Combine(slSrcDir, dll);
                                string dstDll = Path.Combine(dlssDir, dll);
                                if (File.Exists(srcDll) && !File.Exists(dstDll)) File.Copy(srcDll, dstDll, false);
                            }
                        }
                        catch { }
                        env["LARP_STREAMLINE_DIR"] = dlssDir;
                        env["LARP_FG_BACKEND"] = "streamline";
                    }
                }
                }
            }
            else
            {
                env["LARP_FG_BACKEND"] = "ngx";
                env["LARP_PRESENT_QUEUE"] = _gpu.IsNvidia ? "1" : "0";
                if (precompile)
                {
                    // Avoid running FG / Reflex / XeLL on the hidden shader-compile window.
                    env["LARP_FRAME_GENERATION"] = "off";
                    env["LARP_REFLEX"] = "off";
                    env.Remove("LARP_REFLEX_WITH_XEFG");
                }
            }

            args.Add("run");
            args.Add("\"" + gameExe + "\"");
            args.Add("--console");
            args.Add(_cfg.Console);
            args.Add("--execute");

            int streamMb;
            if (_cfg.StreamBudget != "Auto" && int.TryParse(_cfg.StreamBudget, out streamMb) && streamMb > 0)
            {
                if (is4GbOr936 && streamMb < 3072) streamMb = 3072; // Lower than 3072 breaks autosave/phone/map on 4 GB.
                args.Add("--stream-budget"); args.Add(streamMb.ToString(CultureInfo.InvariantCulture));
            }

            if (!precompile && _cfg.AutoSaveBackup) RunAutoSaveBackup(false);

            if (_cfg.SkipIntro) { args.Add("--"); args.Add("-skipToIIS"); }

            _playAfterPreload = false;
            _preloadTotal = 0;
            _activeCacheSubDir = cacheSubDir;
            _activeExePath = larpExe;
            _preloadFlagPath = Path.Combine(_larpRoot, cacheSubDir + @"\pipelines\amer-needs-preload.flag");
            if (precompile)
            {
                env["LARP_PRELOAD"] = "1";
                env["LARP_ONLY_DRAWN"] = fastOnlyDrawn ? "1" : "0";
                env["LARP_CORES"] = "free";
                env["LARP_PIPELINE_HOLD_PRIORITY"] = "normal";
                env["LARP_PRELOAD_FLUSH_S"] = "120";
                var msPre = NativeApi.GetMemoryStatus();
                long ramGb = (long)(msPre.ullTotalPhys >> 30);
                long availCommitGb = (long)(msPre.ullAvailPageFile >> 30);
                double freePhysGb = msPre.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                int maxPreload = ramGb <= 12
                    ? ((availCommitGb >= 14 && freePhysGb >= 6.0) ? 6 : 4)
                    : (ramGb <= 16
                        ? ((availCommitGb >= 12 && freePhysGb >= 6.5) ? 12 : 8)
                        : 16);
                int threads = _cfg.PreloadThreads > 0 && _cfg.PreloadThreads <= _logicalCores
                    ? _cfg.PreloadThreads : Math.Max(2, Math.Min(maxPreload, _logicalCores - 2));
                env["LARP_PRELOAD_THREADS"] = threads.ToString(CultureInfo.InvariantCulture);
            }

            string argLine = string.Join(" ", args);
            string logDir = Path.Combine(_larpRoot, "logs");
            _activeLogPath = Path.Combine(logDir, "play.log");
            _activeArchivePath = Path.Combine(logDir, string.Format("play-{0}.log", DateTime.Now.ToString("yyyyMMdd-HHmmss")));

            bool useTemp60 = _cfg.Force60Hz && !precompile;
            if (_cfg.AfterLaunch == "close" && !precompile && !useTemp60)
            {
                ProcessStartInfo dpsi = new ProcessStartInfo { FileName = "cmd.exe", Arguments = string.Format("/c \"\"{0}\" {1} > \"{2}\" 2>&1\"", larpExe, argLine, _activeLogPath), WorkingDirectory = _larpRoot, UseShellExecute = false, CreateNoWindow = true };
                ScrubAndSetEnv(dpsi, env);
                Process.Start(dpsi);
                Application.Exit();
                return;
            }

            _switchedTo60 = false;
            if (useTemp60)
            {
                _origHz = NativeApi.GetCurrentHz();
                if (_origHz > 65 && NativeApi.SetTempHz(60)) _switchedTo60 = true;
            }

            try
            {
                _txtConsole.Clear();
                _logWriter = new StreamWriter(_activeLogPath, false, new UTF8Encoding(false)) { AutoFlush = true };
                ProcessStartInfo psi = new ProcessStartInfo { FileName = larpExe, Arguments = argLine, WorkingDirectory = _larpRoot, UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                ScrubAndSetEnv(psi, env);

                _activeKind = precompile ? "preload" : "play";
                _activeProc = new Process { StartInfo = psi, EnableRaisingEvents = true };
                _activeProc.OutputDataReceived += OnProcessOutput;
                _activeProc.ErrorDataReceived += OnProcessOutput;
                _activeProc.Exited += OnProcessExited;
                _activeProc.Start();
                _activeProc.BeginOutputReadLine();
                _activeProc.BeginErrorReadLine();

                SetRunningUiState(true, precompile);
                if (precompile) StartHidingPreloadWindow();
                if (_cfg.AfterLaunch == "minimize" && !precompile) { WindowState = FormWindowState.Minimized; NativeApi.TrimWorkingSet(); }
            }
            catch (Exception ex)
            {
                RestoreDisplayIfSwitched(); CloseLogWriter();
                MessageBox.Show("Failed to launch:\n" + ex.Message, "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private static void ScrubAndSetEnv(ProcessStartInfo psi, Dictionary<string, string> env)
        {
            List<string> rm = new List<string>();
            foreach (string k in psi.EnvironmentVariables.Keys)
                if (k.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase) || k.Equals("MIMALLOC_PURGE_DELAY", StringComparison.OrdinalIgnoreCase)) rm.Add(k);
            foreach (string k in rm) psi.EnvironmentVariables.Remove(k);
            foreach (var kv in env) psi.EnvironmentVariables[kv.Key] = kv.Value;
        }

        private static readonly Regex RxPreloadQueued = new Regex(@"earlier runs are queued.*?\bqueued=(\d+)", RegexOptions.Compiled);
        private static readonly Regex RxPreloadBeingMade = new Regex(@"\((\d+) being made\)", RegexOptions.Compiled);

        private void OnProcessOutput(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            string line = e.Data;
            lock (_logLock) { if (_logWriter != null) { try { _logWriter.WriteLine(line); } catch { } } }
            if (IsHandleCreated && !IsDisposed)
            {
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        if (_txtConsole.TextLength > 180000) _txtConsole.Text = _txtConsole.Text.Substring(_txtConsole.TextLength - 90000);
                        _txtConsole.AppendText(line + Environment.NewLine);
                        if (_activeKind == "preload")
                        {
                            long n;
                            Match q = RxPreloadQueued.Match(line);
                            if (q.Success && long.TryParse(q.Groups[1].Value, out n) && n > 0) _preloadTotal = n;
                            Match b = RxPreloadBeingMade.Match(line);
                            if (b.Success && long.TryParse(b.Groups[1].Value, out n))
                            {
                                if (n > _preloadTotal) _preloadTotal = n;
                                if (_preloadTotal > 0)
                                {
                                    long done = Math.Max(0, _preloadTotal - n);
                                    int pct = (int)Math.Max(0, Math.Min(100, (done * 100L) / _preloadTotal));
                                    if (_progPreload.Style != ProgressBarStyle.Continuous) _progPreload.Style = ProgressBarStyle.Continuous;
                                    _progPreload.Value = pct;
                                    _lblPreloadStat.Text = string.Format("{0:N0} / {1:N0} ({2}%)", done, _preloadTotal, pct);
                                }
                            }
                        }
                    }));
                }
                catch { }
            }
        }

        private void OnProcessExited(object sender, EventArgs e)
        {
            int code = -1;
            try { if (_activeProc != null) code = _activeProc.ExitCode; } catch { }
            CloseLogWriter();
            try { if (File.Exists(_activeLogPath) && !string.IsNullOrEmpty(_activeArchivePath)) File.Copy(_activeLogPath, _activeArchivePath, true); } catch { }
            RestoreDisplayIfSwitched();
            if (IsHandleCreated && !IsDisposed)
            {
                try
                {
                    string endedKind = _activeKind;
                    BeginInvoke(new Action(() =>
                    {
                        StopHidingPreloadWindow();
                        bool preloadOk = endedKind == "preload" && code == 0;
                        bool warmNow = !string.IsNullOrEmpty(_activeCacheSubDir) && HasWarmPipelineCache(_activeCacheSubDir);
                        bool clearFlag = ShouldClearPreloadFlag(endedKind, code, warmNow);
                        if (clearFlag)
                        {
                            if (!string.IsNullOrEmpty(_preloadFlagPath)) { try { if (File.Exists(_preloadFlagPath)) File.Delete(_preloadFlagPath); } catch { } }
                            if (!string.IsNullOrEmpty(_activeExePath) && !string.IsNullOrEmpty(_activeCacheSubDir))
                                SaveExePreloadStamp(_activeExePath, _activeCacheSubDir);
                        }
                        bool playNext = preloadOk && _playAfterPreload;
                        _playAfterPreload = false; _preloadFlagPath = null; _activeCacheSubDir = null; _activeExePath = null;
                        Process endedProc = _activeProc;
                        _activeProc = null;
                        try { if (endedProc != null) endedProc.Dispose(); } catch { }
                        SetRunningUiState(false, false);
                        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                        RefreshReadiness();
                        if (code != 0) _lblHeroStatus.Text = string.Format("Exited with code {0} (see Logs)", code);
                        if (playNext) LaunchGame(false);
                    }));
                }
                catch { }
            }
        }

        private void SetRunningUiState(bool running, bool precompile)
        {
            _btnPlay.Enabled = !running;
            _btnPlay.Visible = !running;
            _btnPreload.Enabled = !running;
            _btnStop.Visible = running;
            if (running) _btnStop.BringToFront();
            _progPreload.Visible = running && precompile;
            _lblPreloadStat.Visible = running && precompile;
            if (running)
            {
                _progPreload.Style = precompile ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
                if (precompile) _progPreload.MarqueeAnimationSpeed = 28;
                _progPreload.Value = 0;
                _lblPreloadStat.Text = precompile ? "Preparing..." : "";
                _lblHeroStatus.Text = precompile ? "Compiling shaders in background..." : "Running...";
            }
            else
            {
                _progPreload.Style = ProgressBarStyle.Continuous;
                _progPreload.Value = 0;
            }
        }

        private void StartHidingPreloadWindow()
        {
            StopHidingPreloadWindow();
            _hideTimer = new System.Windows.Forms.Timer { Interval = 100 };
            _hideTimer.Tick += (s, e) =>
            {
                try
                {
                    if (_activeProc == null || _activeProc.HasExited || _activeKind != "preload") { StopHidingPreloadWindow(); return; }
                    NativeApi.HideProcessWindows(_activeProc.Id);
                }
                catch { }
            };
            _hideTimer.Start();
        }

        private void StopHidingPreloadWindow()
        {
            if (_hideTimer == null) return;
            try { _hideTimer.Stop(); _hideTimer.Dispose(); } catch { }
            _hideTimer = null;
        }

        private bool HasNeedsPreloadFlag(string cacheSubDir)
        {
            try { return File.Exists(Path.Combine(_larpRoot, cacheSubDir + @"\pipelines\amer-needs-preload.flag")); }
            catch { return false; }
        }

        private static string ComputeExeStamp(string exePath)
        {
            try
            {
                if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return "";
                FileInfo fi = new FileInfo(exePath);
                return string.Format(CultureInfo.InvariantCulture, "{0}|{1}", fi.Length, fi.LastWriteTimeUtc.Ticks);
            }
            catch { return ""; }
        }

        private bool NeedsExePreload(string exePath, string cacheSubDir)
        {
            try
            {
                string current = ComputeExeStamp(exePath);
                if (string.IsNullOrEmpty(current)) return false;
                string stampPath = Path.Combine(_larpRoot, cacheSubDir + @"\exe-preload.stamp");
                if (!File.Exists(stampPath))
                {
                    if (HasWarmPipelineCache(cacheSubDir)) SaveExePreloadStamp(exePath, cacheSubDir);
                    return false;
                }
                string prev = File.ReadAllText(stampPath, Encoding.UTF8).Trim();
                return !string.Equals(prev, current, StringComparison.Ordinal);
            }
            catch { return false; }
        }

        private void SaveExePreloadStamp(string exePath, string cacheSubDir)
        {
            try
            {
                string current = ComputeExeStamp(exePath);
                if (string.IsNullOrEmpty(current)) return;
                string cacheDir = Path.Combine(_larpRoot, cacheSubDir);
                Directory.CreateDirectory(cacheDir);
                File.WriteAllText(Path.Combine(cacheDir, "exe-preload.stamp"), current, new UTF8Encoding(false));
            }
            catch { }
        }

        private void StopActiveProcess() { _playAfterPreload = false; try { if (_activeProc != null && !_activeProc.HasExited) _activeProc.Kill(); } catch { } }
        private void CloseLogWriter() { lock (_logLock) { if (_logWriter != null) { try { _logWriter.Flush(); _logWriter.Dispose(); } catch { } _logWriter = null; } } }
        private void RestoreDisplayIfSwitched() { if (!_switchedTo60) return; _switchedTo60 = false; try { if (_origHz > 0) NativeApi.SetTempHz((uint)_origHz); else NativeApi.RestoreDefaultHz(); } catch { } }

        private static void EnsureHighPerfGpuSilent(string larpExe)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences"))
                    k.SetValue(Path.GetFullPath(larpExe), "GpuPreference=2;SwapEffectUpgradeEnable=1;", RegistryValueKind.String);
            }
            catch { }
        }

        private void ApplyWindowsHighPerfGpuPref()
        {
            EnsureHighPerfGpuSilent(Path.Combine(_larpRoot, @"bin\larp.exe"));
            string legacyExe = Path.Combine(_larpRoot, @"bin\legacy\larp-legacy.exe");
            if (File.Exists(legacyExe)) EnsureHighPerfGpuSilent(legacyExe);
            RefreshReadiness();
            MessageBox.Show("Windows High-Performance GPU preference applied for Daru binaries.", "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void StartNvHeapCheckAsync()
        {
            if (!_gpu.IsNvidia) return;
            Thread t = new Thread(() =>
            {
                int? mb = QueryNvShaderHeapSync();
                if (!IsHandleCreated || IsDisposed) return;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        _nvShaderHeapMb = mb;
                        RefreshReadiness();
                    }));
                }
                catch { }
            }) { IsBackground = true };
            t.Start();
        }

        private int? QueryNvShaderHeapSync()
        {
            string larpExe = Path.Combine(_larpRoot, @"bin\larp.exe");
            if (!_gpu.IsNvidia || !File.Exists(larpExe)) return null;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = larpExe,
                    Arguments = "nv-profile",
                    WorkingDirectory = _larpRoot,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                using (Process p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(3000);
                    Match m = Regex.Match(stdout, @"shader heap\s+(\d+)\s+MiB", RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        int parsed;
                        if (int.TryParse(m.Groups[1].Value, out parsed)) return parsed;
                    }
                    if (stdout.IndexOf("not set", StringComparison.OrdinalIgnoreCase) >= 0 || stdout.IndexOf("512 MiB", StringComparison.OrdinalIgnoreCase) >= 0)
                        return 512;
                }
            }
            catch { }
            return null;
        }

        private void ConfigureCompileThreads()
        {
            string current = _cfg.PreloadThreads == 0 ? "Auto" : _cfg.PreloadThreads.ToString(CultureInfo.InvariantCulture);
            string value = ModernDropdown.PromptCustom(this, current, _pal);
            if (value == null) return;
            int threads = 0;
            if (!value.Equals("Auto", StringComparison.OrdinalIgnoreCase) &&
                (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out threads) || threads < 1 || threads > _logicalCores))
            {
                MessageBox.Show(this, "Enter Auto or a thread count from 1 to " + _logicalCores + ".", "Compile threads", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            _cfg.PreloadThreads = threads;
            SaveConfigSilent();
        }

        private void ApplyNvShaderHeap()
        {
            if (!_gpu.IsNvidia) return;
            string larpExe = Path.Combine(_larpRoot, @"bin\larp.exe");
            if (!File.Exists(larpExe)) { MessageBox.Show("bin\\larp.exe not found.", "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error); return; }

            int suggested = _gpu.IsMidOrLowVram ? 1024 : 2048;
            string entered = ModernDropdown.PromptCustom(this,
                (_nvShaderHeapMb.HasValue && _nvShaderHeapMb.Value > 0 ? _nvShaderHeapMb.Value : suggested).ToString(CultureInfo.InvariantCulture), _pal);
            if (entered == null) return;
            int targetMb;
            if (!int.TryParse(entered, NumberStyles.None, CultureInfo.InvariantCulture, out targetMb) || targetMb < 1 || targetMb > 4095)
            {
                MessageBox.Show(this, "Enter a whole number from 1 to 4095 MiB.", "Shader heap", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (MessageBox.Show(this, "Apply " + targetMb + " MiB to the NVIDIA driver profile? The driver may reject this value.",
                "Shader heap", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = larpExe,
                    Arguments = "nv-profile --mb " + targetMb.ToString(CultureInfo.InvariantCulture),
                    WorkingDirectory = _larpRoot,
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (Process p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(15000);
                }
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223) return; // User cancelled UAC
                MessageBox.Show("Failed to set NVIDIA Shader Heap:\n" + ex.Message, "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to set NVIDIA Shader Heap:\n" + ex.Message, "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            _nvShaderHeapMb = QueryNvShaderHeapSync();
            RefreshReadiness();
            if (_nvShaderHeapMb.HasValue && _nvShaderHeapMb.Value == targetMb)
                MessageBox.Show(string.Format("NVIDIA Shader Heap set to {0} MiB for Daru.", _nvShaderHeapMb.Value), "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Information);
            else
                MessageBox.Show("NVIDIA Shader Heap could not be verified. The driver may reject this value, or the Administrator prompt may have been cancelled.", "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        internal static bool ShouldClearPreloadFlag(string endedKind, int exitCode, bool hasWarmCache)
        {
            if (endedKind == "preload") return exitCode == 0;
            return endedKind == "play" && exitCode == 0 && hasWarmCache;
        }

        private bool HasWarmPipelineCache(string cacheSubDir)
        {
            try
            {
                string pipeDir = Path.Combine(_larpRoot, cacheSubDir + @"\pipelines");
                if (!Directory.Exists(pipeDir)) return false;
                if (!File.Exists(Path.Combine(pipeDir, "created-pipelines.bin"))) return false;
                foreach (string blobDir in Directory.EnumerateDirectories(pipeDir, "blobs-*"))
                {
                    foreach (string mf in Directory.EnumerateFiles(blobDir, "warm-manifest-v1*.bin"))
                        if (new FileInfo(mf).Length > 0) return true;
                    string pack0 = Path.Combine(blobDir, "pack-0.amri");
                    if (File.Exists(pack0) && new FileInfo(pack0).Length > 0) return true;
                    if (Directory.EnumerateDirectories(blobDir).Take(16).Count() >= 16) return true;
                }
            }
            catch { }
            return false;
        }

        private bool CheckFreeRamBeforeLaunch(bool precompile)
        {
            while (true)
            {
                var ms = NativeApi.GetMemoryStatus();
                double totalPhysGb = ms.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                double freeRamGb = ms.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                double availCommitGb = ms.ullAvailPageFile / (1024.0 * 1024.0 * 1024.0);

                bool isSmallRam = totalPhysGb <= 13.0;
                double minFreeRamGb = precompile ? (isSmallRam ? 6.5 : 10.0) : (isSmallRam ? 6.0 : 9.0);
                double minAvailCommitGb = precompile ? (isSmallRam ? 12.0 : 14.0) : 10.0;

                if (freeRamGb >= minFreeRamGb && availCommitGb >= minAvailCommitGb)
                    return true;

                string topApps = GetTopMemoryAppsText(5);
                DialogResult dr = ShowLowRamDialog(precompile, totalPhysGb, freeRamGb, minFreeRamGb, availCommitGb, minAvailCommitGb, topApps);
                if (dr == DialogResult.Ignore) return true;
                if (dr != DialogResult.Retry) return false;
                RefreshReadiness();
            }
        }

        private static string GetTopMemoryAppsText(int maxItems)
        {
            HashSet<string> sys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Idle", "System", "Registry", "Memory Compression", "smss", "csrss",
                "wininit", "services", "lsass", "svchost", "dwm", "fontdrvhost",
                "sihost", "ctfmon", "taskhostw", "SearchIndexer", "SecurityHealthService",
                "MsMpEng", "NisSrv", "audiodg", "spoolsv", "WmiPrvSE", "AmerLauncher", "DaruLauncher"
            };
            Dictionary<string, long> memByName = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> countByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            try
            {
                Process[] procs = Process.GetProcesses();
                for (int i = 0; i < procs.Length; i++)
                {
                    Process p = procs[i];
                    try
                    {
                        string name = p.ProcessName;
                        if (string.IsNullOrEmpty(name) || sys.Contains(name)) continue;
                        long ws = p.WorkingSet64;
                        if (ws <= 0) continue;
                        long prevMem;
                        memByName[name] = (memByName.TryGetValue(name, out prevMem) ? prevMem : 0L) + ws;
                        int prevCnt;
                        countByName[name] = (countByName.TryGetValue(name, out prevCnt) ? prevCnt : 0) + 1;
                    }
                    catch { }
                    finally
                    {
                        try { p.Dispose(); } catch { }
                    }
                }
            }
            catch { }

            List<KeyValuePair<string, long>> top = memByName
                .Where(kv => kv.Value >= (100L << 20))
                .OrderByDescending(kv => kv.Value)
                .Take(maxItems)
                .ToList();

            if (top.Count == 0)
                return "  (No large background apps detected above 100 MB)";

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < top.Count; i++)
            {
                string n = top[i].Key;
                double mb = top[i].Value / (1024.0 * 1024.0);
                int cnt = countByName.ContainsKey(n) ? countByName[n] : 1;
                if (i > 0) sb.AppendLine();
                if (cnt > 1)
                    sb.AppendFormat(CultureInfo.InvariantCulture, "  \u2022  {0} ({1} proc): {2:N0} MB", n, cnt, mb);
                else
                    sb.AppendFormat(CultureInfo.InvariantCulture, "  \u2022  {0}: {1:N0} MB", n, mb);
            }
            return sb.ToString();
        }

        private DialogResult ShowLowRamDialog(bool precompile, double totalPhysGb, double freeRamGb, double minFreeRamGb, double availCommitGb, double minAvailCommitGb, string topApps)
        {
            string actionName = precompile ? "Compile Shaders" : "Play GTA VI";
            string msg = string.Format(
                CultureInfo.InvariantCulture,
                "Free system memory is low before {0}:\n" +
                "  \u2022  Free RAM: {1:F1} / {2:F1} GB  (recommended >= {3:F1} GB)\n" +
                "  \u2022  Available commit: {4:F1} GB  (recommended >= {5:F1} GB)\n\n" +
                "Low free RAM can trigger Windows paging, heavy shader-compile slowdowns, or stutters.\n\n" +
                "Heaviest running apps (close these first if possible):\n{6}",
                actionName, freeRamGb, totalPhysGb, minFreeRamGb, availCommitGb, minAvailCommitGb, topApps);

            using (Form dlg = new Form
            {
                Text = "Daru — Low Free RAM Warning",
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                ClientSize = new Size(490, 290),
                BackColor = _pal.BgElevated,
                ForeColor = _pal.Fg,
                Font = new Font("Segoe UI", 9.0f)
            })
            {
                dlg.HandleCreated += (s, e) => NativeApi.SetTitleBarTheme(dlg.Handle, _pal.IsDark);
                Label lbl = new Label
                {
                    Text = msg,
                    UseMnemonic = false,
                    Location = new Point(18, 16),
                    Size = new Size(454, 212),
                    ForeColor = _pal.Fg
                };
                Button btnRetry = new Button
                {
                    Text = "Check Again",
                    DialogResult = DialogResult.Retry,
                    Location = new Point(18, 240),
                    Size = new Size(124, 34),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = _pal.Accent,
                    ForeColor = _pal.AccentFg
                };
                btnRetry.FlatAppearance.BorderSize = 0;
                Button btnAnyway = new Button
                {
                    Text = "Launch Anyway",
                    DialogResult = DialogResult.Ignore,
                    Location = new Point(230, 240),
                    Size = new Size(134, 34),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = _pal.Surface,
                    ForeColor = _pal.Fg
                };
                btnAnyway.FlatAppearance.BorderColor = _pal.Border;
                Button btnCancel = new Button
                {
                    Text = "Cancel",
                    DialogResult = DialogResult.Cancel,
                    Location = new Point(374, 240),
                    Size = new Size(98, 34),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = _pal.Surface,
                    ForeColor = _pal.Fg
                };
                btnCancel.FlatAppearance.BorderColor = _pal.Border;
                dlg.Controls.AddRange(new Control[] { lbl, btnRetry, btnAnyway, btnCancel });
                dlg.AcceptButton = btnRetry;
                dlg.CancelButton = btnCancel;
                return dlg.ShowDialog(this);
            }
        }

        private static void QueryPagefileStatus(out bool missing, out bool lowCommit, out long totalPhysMb, out long commitLimitMb, out long pageFileMb, out string summary, out string heroMsg)
        {
            var ms = NativeApi.GetMemoryStatus();
            totalPhysMb = (long)(ms.ullTotalPhys >> 20);
            commitLimitMb = (long)(ms.ullTotalPageFile >> 20);
            pageFileMb = Math.Max(0L, commitLimitMb - totalPhysMb);

            bool hasExistingReg = false;
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management"))
                {
                    if (k != null)
                    {
                        string[] ex = k.GetValue("ExistingPageFiles") as string[];
                        if (ex != null && ex.Any(s => !string.IsNullOrWhiteSpace(s))) hasExistingReg = true;
                    }
                }
            }
            catch { hasExistingReg = pageFileMb >= 1024; }

            missing = !hasExistingReg || pageFileMb < 1024;
            lowCommit = !missing && ((totalPhysMb <= 17408 && commitLimitMb < 28672) || commitLimitMb < 24576);

            double pfGb = pageFileMb / 1024.0;
            double commitGb = commitLimitMb / 1024.0;
            if (missing)
            {
                summary = "Missing! (0 GB)";
                heroMsg = "No Windows Paging File detected (causes OOM crashes/stalls) — click Fix Pagefile.";
            }
            else if (lowCommit)
            {
                summary = string.Format(CultureInfo.InvariantCulture, "Low ({0:F0}G PF / {1:F0}G)", pfGb, commitGb);
                heroMsg = string.Format(CultureInfo.InvariantCulture, "Low Windows Pagefile / Commit Limit ({0:F0} GB) — click Fix Pagefile (24-32 GB recommended).", commitGb);
            }
            else
            {
                summary = string.Format(CultureInfo.InvariantCulture, "{0:F0}G PF / {1:F0}G OK", pfGb, commitGb);
                heroMsg = "";
            }
        }

        private void ApplyPagefileFix()
        {
            DriveInfo bestDrive = null;
            try
            {
                string larpDriveRoot = Path.GetPathRoot(_larpRoot) ?? "";
                var fixedDrives = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).ToList();
                bestDrive = fixedDrives.FirstOrDefault(d => string.Equals(d.Name, larpDriveRoot, StringComparison.OrdinalIgnoreCase) && d.AvailableFreeSpace >= 38L * 1024 * 1024 * 1024)
                    ?? fixedDrives.OrderByDescending(d => d.AvailableFreeSpace).FirstOrDefault();
            }
            catch { }

            if (bestDrive == null)
            {
                MessageBox.Show("Could not detect a ready local drive for pagefile.sys.", "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            long freeGb = bestDrive.AvailableFreeSpace / (1024L * 1024L * 1024L);
            int initMb = freeGb >= 75 ? 50000 : (freeGb >= 40 ? 24576 : (freeGb >= 28 ? 16384 : 0));
            int maxMb  = freeGb >= 75 ? 60000 : (freeGb >= 40 ? 32768 : (freeGb >= 28 ? 24576 : 0));
            if (initMb == 0)
            {
                ShowPagefileGuide();
                return;
            }

            string pfPath = bestDrive.Name.TrimEnd('\\') + "\\pagefile.sys";
            DialogResult confirm = MessageBox.Show(
                string.Format("Configure Windows Paging File on {0} ({1}–{2} MB; {3} GB free)?\n\n" +
                    "Yes = Auto-apply (1 Admin UAC prompt + restart)\n" +
                    "No = Show manual 50000-60000 MB SSD guide\n" +
                    "Cancel = Close",
                    pfPath, initMb, maxMb, freeGb),
                "Daru — Fix Windows Paging File",
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Question);
            if (confirm == DialogResult.No) { ShowPagefileGuide(); return; }
            if (confirm != DialogResult.Yes) return;

            string psScript = string.Format(CultureInfo.InvariantCulture,
                "$ErrorActionPreference='Stop'; " +
                "$cs=Get-CimInstance Win32_ComputerSystem; " +
                "if($cs.AutomaticManagedPagefile){{ Set-CimInstance -InputObject $cs -Property @{{AutomaticManagedPagefile=$false}} }}; " +
                "Get-CimInstance Win32_PageFileSetting -ErrorAction SilentlyContinue | Remove-CimInstance -ErrorAction SilentlyContinue; " +
                "New-CimInstance -ClassName Win32_PageFileSetting -Property @{{Name='{0}';InitialSize={1};MaximumSize={2}}} | Out-Null",
                pfPath.Replace("'", "''"), initMb, maxMb);
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(psScript));

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = "-NoProfile -ExecutionPolicy Bypass -EncodedCommand " + encoded,
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using (Process p = Process.Start(psi))
                {
                    if (p != null) p.WaitForExit(20000);
                    if (p == null || p.ExitCode != 0)
                    {
                        MessageBox.Show("Windows Paging File update did not complete (exit code " + (p != null ? p.ExitCode.ToString(CultureInfo.InvariantCulture) : "?") + ").",
                            "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                }
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223) return;
                MessageBox.Show("Failed to configure Windows Paging File:\n" + ex.Message, "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to configure Windows Paging File:\n" + ex.Message, "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            RefreshReadiness();
            MessageBox.Show(string.Format("Windows Paging File configured ({0}: {1}–{2} MB).\nPlease restart Windows so the new virtual memory commit limit becomes active.", pfPath, initMb, maxMb),
                "Daru — Restart Recommended", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static List<string> ReadEmbeddedGzipLines(string resourceName)
        {
            List<string> lines = new List<string>();
            try
            {
                using (Stream raw = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
                {
                    if (raw == null) return lines;
                    using (GZipStream gz = new GZipStream(raw, CompressionMode.Decompress))
                    using (StreamReader sr = new StreamReader(gz, Encoding.UTF8))
                    {
                        string line;
                        while ((line = sr.ReadLine()) != null)
                        {
                            string t = line.Trim();
                            if (t.Length == 32) lines.Add(t);
                        }
                    }
                }
            }
            catch { }
            return lines;
        }

        private void MergePipelineKeyFile(string targetPath, string siblingPath, string embeddedResourceName, int maxEntries)
        {
            try
            {
                HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
                List<string> merged = new List<string>();
                int initialCount = 0;

                if (File.Exists(targetPath))
                {
                    foreach (string rawLine in File.ReadAllLines(targetPath, Encoding.UTF8))
                    {
                        string t = rawLine.Trim();
                        if (t.Length > 0 && seen.Add(t))
                        {
                            merged.Add(t);
                            initialCount++;
                        }
                    }
                }

                if (!string.IsNullOrEmpty(siblingPath) && File.Exists(siblingPath))
                {
                    foreach (string rawLine in File.ReadAllLines(siblingPath, Encoding.UTF8))
                    {
                        if (merged.Count >= maxEntries) break;
                        string t = rawLine.Trim();
                        if (t.Length > 0 && seen.Add(t)) merged.Add(t);
                    }
                }

                if (merged.Count < maxEntries)
                {
                    foreach (string hash in ReadEmbeddedGzipLines(embeddedResourceName))
                    {
                        if (merged.Count >= maxEntries) break;
                        if (seen.Add(hash)) merged.Add(hash);
                    }
                }

                if (merged.Count > initialCount || (!File.Exists(targetPath) && merged.Count > 0))
                {
                    string dir = Path.GetDirectoryName(targetPath);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    File.WriteAllLines(targetPath, merged, new UTF8Encoding(false));
                }
            }
            catch { }
        }

        private void EnsurePipelineSeedAndSync(string cacheSubDir)
        {
            string siblingSubDir = string.Equals(cacheSubDir, @"cache\legacy", StringComparison.OrdinalIgnoreCase)
                ? "cache"
                : @"cache\legacy";
            string targetDir = Path.Combine(_larpRoot, cacheSubDir + @"\pipelines");
            string siblingDir = Path.Combine(_larpRoot, siblingSubDir + @"\pipelines");
            MergePipelineKeyFile(
                Path.Combine(targetDir, "drawn-pipelines.txt"),
                Path.Combine(siblingDir, "drawn-pipelines.txt"),
                "amer_seed_drawn.txt.gz",
                8192);
            MergePipelineKeyFile(
                Path.Combine(targetDir, "quad-pipelines.txt"),
                Path.Combine(siblingDir, "quad-pipelines.txt"),
                "amer_seed_quad.txt.gz",
                4096);
        }

        private void TrimDrawnPipelines(string cacheSubDir)
        {
            string f = Path.Combine(_larpRoot, cacheSubDir + @"\pipelines\drawn-pipelines.txt");
            if (!File.Exists(f)) return;
            try
            {
                string[] raw = File.ReadAllLines(f, Encoding.UTF8).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();
                if (raw.Length <= 8192) return;
                HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
                List<string> kept = new List<string>(8192);
                int head = Math.Min(2048, raw.Length);
                for (int i = 0; i < head; i++) if (seen.Add(raw[i])) kept.Add(raw[i]);
                List<string> tail = new List<string>();
                for (int i = raw.Length - 1; i >= head && (kept.Count + tail.Count) < 8192; i--) if (seen.Add(raw[i])) tail.Add(raw[i]);
                tail.Reverse(); kept.AddRange(tail);
                File.WriteAllLines(f, kept, new UTF8Encoding(false));
            }
            catch { }
        }

        private string ComputeShaderReplaceStamp(string srDir)
        {
            if (!Directory.Exists(srDir)) return "none";
            try
            {
                string[] files = Directory.GetFiles(srDir)
                    .Where(f => f.EndsWith(".dxil", StringComparison.OrdinalIgnoreCase)
                        || f.EndsWith(".views", StringComparison.OrdinalIgnoreCase)
                        || f.EndsWith(".interface", StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                StringBuilder sb = new StringBuilder();
                foreach (string f in files)
                {
                    FileInfo fi = new FileInfo(f);
                    sb.Append(fi.Name).Append('|').Append(fi.Length).Append('|').Append(fi.LastWriteTimeUtc.Ticks).Append(';');
                }
                using (SHA256 sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()));
                    return files.Length.ToString(CultureInfo.InvariantCulture) + ":" + BitConverter.ToString(hash).Replace("-", "");
                }
            }
            catch { return "err"; }
        }

        private void InvalidateWarmManifestIfShaderReplaceChanged(string srDir, string cacheSubDir)
        {
            string cacheDir = Path.Combine(_larpRoot, cacheSubDir);
            string stampPath = Path.Combine(cacheDir, "shader-replace.stamp");
            string current = ComputeShaderReplaceStamp(srDir);
            try
            {
                Directory.CreateDirectory(cacheDir);
                if (!File.Exists(stampPath))
                {
                    File.WriteAllText(stampPath, current, new UTF8Encoding(false));
                    return;
                }
                string prev = File.ReadAllText(stampPath, Encoding.UTF8).Trim();
                if (!string.Equals(prev, current, StringComparison.Ordinal))
                {
                    foreach (string parent in new[] { cacheDir, Path.Combine(cacheDir, "pipelines") })
                    {
                        if (!Directory.Exists(parent)) continue;
                        foreach (string blobDir in Directory.GetDirectories(parent, "blobs-windows-*"))
                        {
                            foreach (string mf in Directory.GetFiles(blobDir, "warm-manifest-v1*.bin"))
                            {
                                try { File.Delete(mf); } catch { }
                            }
                        }
                    }
                    string pipeDir = Path.Combine(cacheDir, "pipelines");
                    if (Directory.Exists(pipeDir))
                    {
                        try { File.WriteAllText(Path.Combine(pipeDir, "amer-needs-preload.flag"), current, new UTF8Encoding(false)); } catch { }
                    }
                    File.WriteAllText(stampPath, current, new UTF8Encoding(false));
                }
            }
            catch { }
        }

        private static long DeleteDirSafe(string dir)
        {
            if (!Directory.Exists(dir)) return 0;
            long freed = 0;
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories))
                {
                    try { freed += new FileInfo(f).Length; } catch { }
                }
                Directory.Delete(dir, true);
            }
            catch { }
            return freed;
        }

        private static bool IsGameProcessRunning()
        {
            return Process.GetProcessesByName("larp").Length > 0 || Process.GetProcessesByName("larp-legacy").Length > 0;
        }

        private void ClearCompiledShaderCache()
        {
            if ((_activeProc != null && !_activeProc.HasExited) || IsGameProcessRunning())
            {
                MessageBox.Show("Please close the game before clearing the shader cache.", "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult dr = MessageBox.Show(
                "Clear compiled shader cache & driver pipeline blobs?\n\n" +
                "Deletes: cache\\shaders\\ and blobs-windows-* (warm-manifest) in Standard & Legacy caches.\n" +
                "Preserves: saves (data\\), settings.ini, DirectStorage cache, and pipeline list.\n\n" +
                "Run 'Compile Shaders' once after clearing for smooth gameplay.",
                "Daru — Clear Shader Cache",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (dr != DialogResult.Yes) return;

            long freedBytes = 0;
            foreach (string relCache in new[] { "cache", @"cache\legacy" })
            {
                string cacheDir = Path.Combine(_larpRoot, relCache);
                if (!Directory.Exists(cacheDir)) continue;
                string shadersDir = Path.Combine(cacheDir, "shaders");
                freedBytes += DeleteDirSafe(shadersDir);
                Directory.CreateDirectory(shadersDir);

                foreach (string parent in new[] { cacheDir, Path.Combine(cacheDir, "pipelines") })
                {
                    if (!Directory.Exists(parent)) continue;
                    try
                    {
                        foreach (string blobDir in Directory.GetDirectories(parent, "blobs-windows-*"))
                            freedBytes += DeleteDirSafe(blobDir);
                    }
                    catch { }
                }
                try
                {
                    foreach (string sName in new[] { "shader-replace.stamp", "exe-preload.stamp" })
                    {
                        string stampPath = Path.Combine(cacheDir, sName);
                        if (File.Exists(stampPath)) File.Delete(stampPath);
                    }
                    foreach (string mfName in new[] { "amer-preloaded.txt", "amer-needs-preload.flag" })
                    {
                        string mfPath = Path.Combine(cacheDir, @"pipelines\" + mfName);
                        if (File.Exists(mfPath)) File.Delete(mfPath);
                    }
                }
                catch { }
            }

            RefreshReadiness();
            double mb = freedBytes / (1024.0 * 1024.0);
            string sizeStr = mb >= 1024.0 ? string.Format("{0:F2} GB", mb / 1024.0) : string.Format("{0:F1} MB", mb);
            MessageBox.Show(
                string.Format("Cleared {0} of compiled shader & pipeline cache.\nClick 'Compile Shaders' before pressing PLAY.", sizeStr),
                "Daru Launcher",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        private static int ComputeDstorageCapGb(long freeGb)
        {
            var ms = NativeApi.GetMemoryStatus();
            double totalRamGb = ms.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
            int diskCap = freeGb >= 22 ? 12
                : freeGb >= 14 ? 6
                : freeGb >= 10 ? 4
                : freeGb >= 6 ? 2
                : 0;
            int ramCap = totalRamGb > 18.0 ? 12
                : totalRamGb > 13.0 ? 6
                : totalRamGb > 10.0 ? 4
                : 2;
            return Math.Min(diskCap, ramCap);
        }

        private static long GetFreeDiskGb(string path)
        {
            try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))).AvailableFreeSpace / (1024L * 1024L * 1024L); }
            catch { return 0; }
        }

        private static double GetFreeDiskGbExact(string path)
        {
            try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))).AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0); }
            catch { return 0.0; }
        }

        private void BrowseGameFolder()
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = "Select folder containing game_scarlett_master.exe" })
            {
                if (!string.IsNullOrEmpty(_gameDir) && Directory.Exists(_gameDir)) fbd.SelectedPath = _gameDir;
                if (fbd.ShowDialog() == DialogResult.OK)
                {
                    string picked = fbd.SelectedPath.TrimEnd('\\');
                    if (!File.Exists(Path.Combine(picked, "game_scarlett_master.exe")))
                    { MessageBox.Show("game_scarlett_master.exe was not found in that folder.", "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
                    _gameDir = picked;
                    if (_lblGameDirVal != null) _lblGameDirVal.Text = _gameDir;
                    try { File.WriteAllText(Path.Combine(_larpRoot, "game-dir.txt"), _gameDir + Environment.NewLine, new UTF8Encoding(false)); } catch { }
                    RefreshReadiness();
                }
            }
        }

        private static bool HasAnyFile(string dir)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return false;
            try { return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Any(); }
            catch { return false; }
        }

        private static void CopyDirectory(string srcDir, string dstDir)
        {
            Directory.CreateDirectory(dstDir);
            foreach (string file in Directory.GetFiles(srcDir))
                File.Copy(file, Path.Combine(dstDir, Path.GetFileName(file)), true);
            foreach (string sub in Directory.GetDirectories(srcDir))
                CopyDirectory(sub, Path.Combine(dstDir, Path.GetFileName(sub)));
        }

        private static string ResolveSavesFolder(string picked)
        {
            string[] candidates = new[]
            {
                Path.Combine(picked, @"data\7952987A\saves"),
                Path.Combine(picked, @"7952987A\saves"),
                Path.Combine(picked, @"saves\7952987A\saves"),
                Path.Combine(picked, "saves"),
                picked
            };
            foreach (string c in candidates)
            {
                if (HasAnyFile(c))
                {
                    // Guard against accidentally picking an unrelated root folder: must look like saves folder
                    if (c.Equals(picked, StringComparison.OrdinalIgnoreCase))
                    {
                        string leaf = Path.GetFileName(c.TrimEnd('\\')) ?? "";
                        if (!leaf.Equals("saves", StringComparison.OrdinalIgnoreCase) && !Directory.Exists(Path.Combine(c, "0009000000000001")))
                            continue;
                    }
                    return c;
                }
            }
            return null;
        }

        private void TryAutoImportAppDataSaves()
        {
            try
            {
                string localSaves = Path.Combine(_larpRoot, @"data\7952987A\saves");
                if (HasAnyFile(localSaves)) return;
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(appData)) return;
                string srcSaves = Path.Combine(appData, @"larp\data\7952987A\saves");
                if (!HasAnyFile(srcSaves)) return;
                if (string.Equals(Path.GetFullPath(srcSaves).TrimEnd('\\'), Path.GetFullPath(localSaves).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return;
                CopyDirectory(srcSaves, localSaves);
                _importedSaveNotice = "Existing saves imported automatically from %LOCALAPPDATA%\\larp\\data.";
            }
            catch { }
        }

        private void ImportSavesFromFolder()
        {
            using (FolderBrowserDialog fbd = new FolderBrowserDialog { Description = "Select an AMER, VODKA, data, or saves folder" })
            {
                if (fbd.ShowDialog() != DialogResult.OK) return;
                string picked = fbd.SelectedPath.TrimEnd('\\');
                string srcSaves = ResolveSavesFolder(picked);
                if (string.IsNullOrEmpty(srcSaves))
                {
                    MessageBox.Show("No valid save files (7952987A\\saves) were found in that folder.", "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                string localSaves = Path.Combine(_larpRoot, @"data\7952987A\saves");
                if (string.Equals(Path.GetFullPath(srcSaves).TrimEnd('\\'), Path.GetFullPath(localSaves).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show("That is already Daru's active saves folder.", "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                try
                {
                    string backupNote = "";
                    if (HasAnyFile(localSaves))
                    {
                        string bak = Path.Combine(_larpRoot, @"data\7952987A\saves.before-import-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".bak");
                        CopyDirectory(localSaves, bak);
                        backupNote = "\nPrevious saves backed up to:\n" + bak;
                    }
                    CopyDirectory(srcSaves, localSaves);
                    RefreshReadiness();
                    MessageBox.Show("Saves imported successfully from:\n" + srcSaves + backupNote, "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Failed to import saves:\n" + ex.Message, "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void OpenControlsIni()
        {
            string p = Path.Combine(_larpRoot, "controls.ini");
            if (!File.Exists(p)) { string ex = Path.Combine(_larpRoot, "controls.example.ini"); if (File.Exists(ex)) File.Copy(ex, p); }
            if (File.Exists(p)) Process.Start("notepad.exe", "\"" + p + "\"");
        }

        private static void OpenFolder(string dir) { if (!Directory.Exists(dir)) Directory.CreateDirectory(dir); Process.Start("explorer.exe", "\"" + dir + "\""); }

        // ====================================================================
        // Official Upscaler Runtime Downloader (SHA-256 Verified)
        // ====================================================================
        private void SetDownloadUiState(bool active, string statusText)
        {
            _downloadingRuntimes = active;
            _btnPlay.Enabled = !active;
            _btnPreload.Enabled = !active;
            if (_btnDlDlss != null) _btnDlDlss.Enabled = !active;
            if (_btnDlFsr != null) _btnDlFsr.Enabled = !active;
            if (_btnDlXess != null) _btnDlXess.Enabled = !active;
            if (_btnDlReflex != null) _btnDlReflex.Enabled = !active;
            if (_btnDlReflex2 != null) _btnDlReflex2.Enabled = !active;
            if (_btnDlMfg != null) _btnDlMfg.Enabled = !active;
            if (_btnFixAllSetup != null && active) _btnFixAllSetup.Enabled = false;
            if (_btnCheckUpdate != null) _btnCheckUpdate.Enabled = !active;
            if (_btnAdvCheckUpdate != null) _btnAdvCheckUpdate.Enabled = !active;
            _progPreload.Visible = active;
            _lblPreloadStat.Visible = active;
            if (active)
            {
                _btnMissingFix.Visible = false;
                _progPreload.Style = ProgressBarStyle.Continuous;
                _progPreload.Value = 0;
                _lblPreloadStat.Text = "0%";
                _lblHeroStatus.Text = statusText;
                SwitchPage("Play");
            }
            else
            {
                RefreshReadiness();
            }
        }

        // ====================================================================
        // Daru v1.2.0 Helpers: Presets, Custom Res, Mods, SM86, Backups & Auto-Updater
        // ====================================================================
        public static bool IsValidCustomResolution(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return false;
            string[] parts = raw.Trim().Split('x', 'X');
            if (parts.Length != 2) return false;
            int w, h;
            if (!int.TryParse(parts[0].Trim(), out w) || !int.TryParse(parts[1].Trim(), out h)) return false;
            return w >= 640 && w <= 7680 && h >= 360 && h <= 4320 && (w % 2 == 0) && (h % 2 == 0);
        }

        private string GetRamStatusChip()
        {
            try
            {
                var ms = NativeApi.GetMemoryStatus();
                double freeGb = ms.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                double commitGb = ms.ullAvailPageFile / (1024.0 * 1024.0 * 1024.0);
                if (freeGb < 4.0) return string.Format(CultureInfo.InvariantCulture, "\u26A0 RAM low: {0:F1} GB free \u00B7 Pagefile {1:F0} GB", freeGb, commitGb);
                return string.Format(CultureInfo.InvariantCulture, "\u25CF RAM {0:F1} GB free \u00B7 Commit {1:F0} GB", freeGb, commitGb);
            }
            catch { return ""; }
        }

        private void RefreshQuickChips()
        {
            if (_btnChipRain != null) { _btnChipRain.Text = _cfg.RainFix ? "Rain Fix: ON" : "Rain Fix: OFF"; _btnChipRain.Primary = _cfg.RainFix; _btnChipRain.Invalidate(); }
            if (_btnSm86Main != null)
            {
                bool has = HasSm86Files();
                if (_installingSm86) { _btnSm86Main.Text = "Downloading SM86..."; _btnSm86Main.Enabled = false; }
                else if (has) { _btnSm86Main.Text = _cfg.Sm86Enabled ? "SM86 M-INT8: ON" : "SM86 M-INT8: OFF"; _btnSm86Main.Primary = _cfg.Sm86Enabled; _btnSm86Main.Enabled = true; }
                else { _btnSm86Main.Text = "Install SM86 Frame Gen"; _btnSm86Main.Primary = true; _btnSm86Main.Enabled = true; }
                _btnSm86Main.Invalidate();
            }
            if (_lblSm86RowDesc != null)
            {
                bool has = HasSm86Files();
                _lblSm86RowDesc.Text = _installingSm86
                    ? "Downloading & verifying dlssg_for_sm86 v0.4.3-bugfix2..."
                    : (has ? (_cfg.Sm86Enabled ? "Installed & active (M-INT8 + CUDA XeSS-FG, Gen-B mirrored)" : "Installed (click button to turn ON)") : "Optional (6 GB+ recommended) \u00B7 1-click download & install (~139 MB, SHA-256 verified)");
            }
            if (_btnChipLowLat != null) { _btnChipLowLat.Text = _cfg.LowLatencyFg ? "Low-Lat FG: ON" : "Low-Lat FG: OFF"; _btnChipLowLat.Primary = _cfg.LowLatencyFg; _btnChipLowLat.Invalidate(); }
            if (_btnChipBackup != null) { _btnChipBackup.Text = _cfg.AutoSaveBackup ? "Auto Backup: ON" : "Auto Backup: OFF"; _btnChipBackup.Primary = _cfg.AutoSaveBackup; _btnChipBackup.Invalidate(); }
            foreach (var kv in _presetCards) kv.Value.Invalidate();
        }

        private void ApplyDaruPreset(string presetId, string vramTier, bool showSummary)
        {
            DaruPresetSpec p = FindPreset(presetId);
            bool is6 = string.Equals(vramTier, "6 GB", StringComparison.OrdinalIgnoreCase);
            _loadingUi = true;
            try
            {
                _cfg.PresetId = p.Id;
                _cfg.VramMode = is6 ? "6 GB" : "4 GB";
                _cfg.Optimize4GbVram = !is6;
                _cfg.Optimize6GbVram = is6;
                _cfg.Console = "series-s";
                _cfg.Resolution = p.Res;
                _cfg.UpscalerScale = p.Scale;
                _cfg.Sharpening = p.Sharp;
                _cfg.FrameGen = p.FrameGen;
                _cfg.FpsCap = "60";
                _cfg.LowLatencyFg = true;
                _cfg.ForceAf = is6 ? "16" : "8";
                _cfg.StreamBudget = "Auto";
                if (!_cfg.GtxMode && _gpu.IsNvidia && !_gpu.IsGtx16 && !_gpu.IsLegacyNoMesh)
                {
                    _cfg.Upscaler = "dlss";
                    _cfg.DlssPreset = "L";
                    _cfg.Reflex = "boost";
                    _cfg.FrameGenerator = "xess";
                }
                else
                {
                    _cfg.Upscaler = "fsr";
                    _cfg.FrameGenerator = "fsr";
                }

                string iniPath = GameSettingsIni.GetPath(_larpRoot);
                Directory.CreateDirectory(Path.GetDirectoryName(iniPath));
                var kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                kv["texture_detail"] = is6 ? "full" : "1 level down";
                kv["crowd_density"] = is6 ? "75%" : "40%";
                kv["traffic_density"] = is6 ? "75%" : "40%";
                kv["vrs_enabled"] = "on";
                kv["vehicle_hd_count"] = is6 ? "2" : "0";
                kv["small_cull_threshold"] = is6 ? "0.5" : "1";
                kv["max_tex_upgrades_per_frame"] = "20";
                kv["object_detail_distance"] = "0.5";
                kv["motion_blur"] = "on";
                kv["depth_of_field"] = "on";
                kv["vignette"] = "on";
                kv["film_grain"] = "on";
                kv["lens_flares"] = "on";
                kv["chromatic_aberration"] = "off";
                kv["color_filter"] = "Off";
                kv["rt_local_shadows"] = "low";
                kv["rt_lod_light_shadows"] = "off";
                kv["rt_directional_shadows"] = "low";
                kv["bvh_quality"] = "low";
                kv["directional_shadow_quality"] = is6 ? "medium" : "low";
                kv["rain_fix"] = _cfg.RainFix ? "on" : "off";
                GameSettingsIni.Save(iniPath, kv);

                if (_qRes != null) _qRes.SelectedValue = _cfg.Resolution;
                if (_qScale != null) _qScale.SelectedValue = _cfg.UpscalerScale;
                if (_qFg != null) _qFg.SelectedValue = _cfg.FrameGen;
                if (_qUpscaler != null) _qUpscaler.SelectedValue = _cfg.Upscaler;
                if (_qFgBackend != null) _qFgBackend.SelectedValue = _cfg.FrameGenerator;
                if (_qConsole != null) _qConsole.SelectedValue = "Series S";
                if (_qFps != null) _qFps.SelectedValue = _cfg.FpsCap;
                if (_segPresetTier != null) _segPresetTier.SelectedValue = _cfg.VramMode;
                if (_qOpt4Gb != null) _qOpt4Gb.Checked = !is6;
                if (_qOpt6Gb != null) _qOpt6Gb.Checked = is6;
                if (_ddScale != null) _ddScale.SelectedValue = _cfg.UpscalerScale;
                if (_ddFgGen != null) _ddFgGen.SelectedValue = _cfg.FrameGen;
                if (_ddFgBackend != null) _ddFgBackend.SelectedValue = _cfg.FrameGenerator;
                if (_ddSharpening != null) _ddSharpening.SelectedValue = _cfg.Sharpening;
                if (_ddDlssPreset != null) _ddDlssPreset.SelectedValue = _cfg.DlssPreset;
                if (_segForceAf != null) _segForceAf.SelectedValue = _cfg.ForceAf;
                if (_segReflex != null) _segReflex.SelectedValue = _cfg.Reflex;
                LoadIniRows();
            }
            finally { _loadingUi = false; }
            SaveConfigSilent();
            RefreshQuickChips();
            RefreshGpuTileDesc();
            RefreshReadiness();
            if (showSummary)
            {
                string extra = is6
                    ? "6 GB tier: texture_detail=full, AF 16, C75, HD vehicles=2, KEPT_MIPS=64, SUN_ATLAS=1536, VOL_RAYMARCH_LOW=0\n(Note: switching 4 GB <-> 6 GB briefly refreshes the pipeline manifest.)"
                    : "4 GB tier: texture_detail=1 level down, AF 8, C40, HD vehicles=0, KEPT_MIPS=16, SUN_ATLAS=1024, VOL_RAYMARCH_LOW=1, stream_budget>=3072";
                MessageBox.Show("Applied " + p.Title + " (" + _cfg.VramMode + "):\n\n" + p.Res + ", DLSS " + p.Scale + " Preset L, FG " + p.FrameGen + "\n" + extra + "\nShared: PSO_LRU=1 (5400/8), VRS ON, Cinematic FX ON, Rain Fix " + (_cfg.RainFix ? "ON" : "OFF"),
                    "Daru \u2014 Preset Applied", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private bool HasSm86Files()
        {
            string binDir = Path.Combine(_larpRoot, "bin");
            return File.Exists(Path.Combine(binDir, "version.dll"))
                && File.Exists(Path.Combine(binDir, "dlssg_sm86.ini"))
                && Directory.Exists(Path.Combine(binDir, "dlssg_sm86"));
        }

        private void MirrorGenBToStreamline()
        {
            try
            {
                string dlssDir = Path.Combine(_larpRoot, @"bin\dlss");
                string slDir = Path.Combine(_larpRoot, @"bin\streamline");
                Directory.CreateDirectory(slDir);
                foreach (string name in new[] { "nvngx_dlssg.dll", "nvngx_dlss.dll" })
                {
                    string src = Path.Combine(dlssDir, name);
                    string dst = Path.Combine(slDir, name);
                    if (File.Exists(src) && !File.Exists(dst)) File.Copy(src, dst, false);
                }
            }
            catch { }
        }

        private const string Sm86ZipUrl = "https://github.com/sdli1995/dlssg_for_sm86/releases/download/0.4.3-bugfix2/dlssg-release-0.4.3-bugfix2-x64.zip";
        private const string Sm86ZipSha256 = "032735c063d372d52961ca4583d449fa2f800be74d5d6373da3ee9b574bc0860";

        private void OnSm86ChipClicked()
        {
            if (_installingSm86) return;
            if (HasSm86Files())
            {
                _cfg.Sm86Enabled = !_cfg.Sm86Enabled;
                if (_cfg.Sm86Enabled) MirrorGenBToStreamline();
                SaveConfigSilent();
                RefreshQuickChips();
                return;
            }
            // One-click download & install directly from official GitHub release (no Yes/No/Cancel dialog).
            _installingSm86 = true;
            if (_progPreload != null) { _progPreload.Visible = true; _progPreload.Value = 0; }
            if (_lblPreloadStat != null) { _lblPreloadStat.Visible = true; _lblPreloadStat.Text = "0%"; }
            if (_lblHeroStatus != null) _lblHeroStatus.Text = "Downloading SM86 Frame Gen (0.4.3-bugfix2)...";
            RefreshQuickChips();
            string root = _larpRoot;
            Thread t = new Thread(() =>
            {
                string err = null;
                int copied = 0;
                string tmpZip = Path.Combine(root, ".sm86-download.zip");
                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    using (WebClient wc = new WebClient())
                    {
                        wc.Headers.Add("User-Agent", "DaruLauncher/" + AppVersion);
                        ManualResetEvent done = new ManualResetEvent(false);
                        Exception dlErr = null;
                        wc.DownloadProgressChanged += (ds, de) =>
                        {
                            if (!IsHandleCreated || IsDisposed) return;
                            try
                            {
                                int pct = Math.Max(0, Math.Min(90, (int)(de.ProgressPercentage * 0.9)));
                                BeginInvoke(new Action(() =>
                                {
                                    if (_progPreload != null) _progPreload.Value = pct;
                                    if (_lblPreloadStat != null) _lblPreloadStat.Text = de.ProgressPercentage + "%";
                                    if (_lblHeroStatus != null) _lblHeroStatus.Text = string.Format(CultureInfo.InvariantCulture, "Downloading SM86: {0:F0} / {1:F0} MB", de.BytesReceived / 1048576.0, Math.Max(1, de.TotalBytesToReceive) / 1048576.0);
                                }));
                            }
                            catch { }
                        };
                        wc.DownloadFileCompleted += (ds, de) => { dlErr = de.Error; done.Set(); };
                        wc.DownloadFileAsync(new Uri(Sm86ZipUrl), tmpZip);
                        done.WaitOne();
                        if (dlErr != null) throw dlErr;
                    }
                    string actualSha;
                    using (SHA256 sha = SHA256.Create())
                    using (FileStream fs = File.OpenRead(tmpZip))
                        actualSha = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
                    if (!string.Equals(actualSha, Sm86ZipSha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("SHA-256 mismatch on SM86 zip (got " + actualSha + ").");

                    string binDir = Path.Combine(root, "bin");
                    Directory.CreateDirectory(binDir);
                    using (ZipArchive za = ZipFile.OpenRead(tmpZip))
                    {
                        foreach (ZipArchiveEntry e in za.Entries)
                        {
                            if (string.IsNullOrEmpty(e.Name)) continue;
                            string norm = e.FullName.Replace('\\', '/');
                            int smIdx = norm.IndexOf("dlssg_sm86/", StringComparison.OrdinalIgnoreCase);
                            string rel = null;
                            if (norm.EndsWith("/version.dll", StringComparison.OrdinalIgnoreCase) || string.Equals(norm, "version.dll", StringComparison.OrdinalIgnoreCase)) rel = "version.dll";
                            else if (smIdx >= 0) rel = norm.Substring(smIdx).Replace('/', '\\');
                            if (rel == null) continue;
                            string dst = Path.Combine(binDir, rel);
                            Directory.CreateDirectory(Path.GetDirectoryName(dst));
                            e.ExtractToFile(dst, true);
                            copied++;
                        }
                    }
                    string smIni = "[General]\r\nEnabled=1\r\n\r\n[FrameGeneration]\r\nEngine=XeSS\r\nMaxGeneratedFrames=3\r\n\r\n[DLSSG]\r\nOptimized=1\r\nMode=Quality\r\nPreset=A\r\n\r\n[XeSSFG]\r\nMode=Quality\r\nFlowResolution=Middle\r\nUseHudless=Auto\r\n\r\n[SuperResolution]\r\nMode=M-INT8\r\n\r\n[RayReconstruction]\r\nMode=Off\r\n\r\n[Runtime]\r\nMode=Bundled\r\n";
                    File.WriteAllText(Path.Combine(binDir, "dlssg_sm86.ini"), smIni, new UTF8Encoding(false));
                }
                catch (Exception ex) { err = ex.Message; }
                finally { try { if (File.Exists(tmpZip)) File.Delete(tmpZip); } catch { } }

                if (!IsHandleCreated || IsDisposed) return;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        _installingSm86 = false;
                        if (_progPreload != null) _progPreload.Visible = false;
                        if (_lblPreloadStat != null) _lblPreloadStat.Visible = false;
                        if (err != null)
                        {
                            if (_lblHeroStatus != null) _lblHeroStatus.Text = "SM86 install failed: " + err;
                            MessageBox.Show("SM86 download/install failed:\n" + err, "Daru \u2014 SM86", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                        else
                        {
                            MirrorGenBToStreamline();
                            _cfg.Sm86Enabled = true;
                            SaveConfigSilent();
                            if (_lblHeroStatus != null) _lblHeroStatus.Text = "SM86 Frame Gen installed (" + copied + " files) and enabled!";
                        }
                        RefreshQuickChips();
                    }));
                }
                catch { _installingSm86 = false; }
            }) { IsBackground = true };
            t.Start();
        }

        private HashSet<string> GetDisabledModsSet()
        {
            HashSet<string> set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrWhiteSpace(_cfg.DisabledMods))
                foreach (string part in _cfg.DisabledMods.Split(',')) { string t = part.Trim(); if (t.Length > 0) set.Add(t); }
            return set;
        }

        private void RefreshModsList()
        {
            if (_modsListPanel == null) return;
            _modsListPanel.SuspendLayout();
            _modsListPanel.Controls.Clear();
            string modsDir = Path.Combine(_larpRoot, "mods");
            Directory.CreateDirectory(modsDir);
            string[] files = Directory.GetFiles(modsDir, "*.*", SearchOption.TopDirectoryOnly)
                .Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".asi", StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase).ToArray();
            HashSet<string> disabled = GetDisabledModsSet();
            if (_lblModsSummary != null)
                _lblModsSummary.Text = files.Length == 0
                    ? "No .dll / .asi mods in mods\\ yet. Click Add Mod... to install one."
                    : string.Format("{0} mod(s) found \u00B7 {1} enabled (via LARP_MODS_DISABLED).", files.Length, files.Count(f => !disabled.Contains(Path.GetFileName(f))));
            foreach (string path in files)
            {
                string fname = Path.GetFileName(path);
                Panel row = new Panel { Size = new Size(Math.Max(S(500), _modsListPanel.ClientSize.Width - S(28)), S(42)), BackColor = _pal.Surface, Margin = new Padding(0, 0, 0, S(6)) };
                CheckBox cb = new CheckBox { Text = fname, Checked = !disabled.Contains(fname), Location = P(12, 10), AutoSize = true, ForeColor = _pal.Fg, Font = new Font("Segoe UI", 9.0f, FontStyle.Bold) };
                cb.CheckedChanged += (s, e) =>
                {
                    HashSet<string> d = GetDisabledModsSet();
                    if (cb.Checked) d.Remove(fname); else d.Add(fname);
                    _cfg.DisabledMods = string.Join(",", d.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray());
                    SaveConfigSilent();
                    RefreshModsList();
                };
                long kb = 0; try { kb = new FileInfo(path).Length / 1024; } catch { }
                Label sz = new Label { Text = kb + " KB", AutoSize = true, Location = new Point(row.Width - S(84), S(12)), ForeColor = _pal.FgMuted, Font = new Font("Segoe UI", 8.0f) };
                row.Controls.AddRange(new Control[] { cb, sz });
                _modsListPanel.Controls.Add(row);
            }
            _modsListPanel.ResumeLayout();
        }

        private void AddModFileDialog()
        {
            using (OpenFileDialog ofd = new OpenFileDialog { Filter = "Mod files (*.dll;*.asi)|*.dll;*.asi", Multiselect = true, Title = "Add mod DLL / ASI" })
            {
                if (ofd.ShowDialog() != DialogResult.OK) return;
                string modsDir = Path.Combine(_larpRoot, "mods");
                Directory.CreateDirectory(modsDir);
                foreach (string f in ofd.FileNames) File.Copy(f, Path.Combine(modsDir, Path.GetFileName(f)), true);
                RefreshModsList();
            }
        }

        private void DisableAllMods()
        {
            string modsDir = Path.Combine(_larpRoot, "mods");
            if (!Directory.Exists(modsDir)) return;
            var all = Directory.GetFiles(modsDir, "*.*", SearchOption.TopDirectoryOnly)
                .Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".asi", StringComparison.OrdinalIgnoreCase))
                .Select(Path.GetFileName).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray();
            _cfg.DisabledMods = string.Join(",", all);
            SaveConfigSilent();
            RefreshModsList();
        }

        private string RunAutoSaveBackup(bool manual)
        {
            try
            {
                string src = Path.Combine(_larpRoot, @"data\7952987A\saves");
                if (!HasAnyFile(src)) return null;
                string root = Path.Combine(_larpRoot, "save-backups");
                Directory.CreateDirectory(root);
                string tag = (manual ? "manual-" : "auto-") + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                string dst = Path.Combine(root, tag);
                CopyDirectory(src, dst);
                if (!manual)
                {
                    var autos = Directory.GetDirectories(root, "auto-*").OrderByDescending(d => d, StringComparer.OrdinalIgnoreCase).ToArray();
                    for (int i = 5; i < autos.Length; i++) { try { Directory.Delete(autos[i], true); } catch { } }
                }
                return dst;
            }
            catch { return null; }
        }

        private void OnCheckUpdateClicked()
        {
            if (_downloadingRuntimes || _updatingApp) return;
            CheckForUpdatesAsync(true);
        }

        private const string DaruRepo = "devadobe11-pixel/daru-launcher";
        private const string DaruReleasesUrl = "https://github.com/devadobe11-pixel/daru-launcher/releases";
        private bool _checkingUpdate;

        public static bool IsNewerVersion(string tag, string current)
        {
            string ta = (tag ?? "").Trim().TrimStart('v', 'V');
            string tb = (current ?? "").Trim().TrimStart('v', 'V');
            string[] pa = ta.Split(new[] { '-' }, 2);
            string[] pb = tb.Split(new[] { '-' }, 2);
            Version va, vb;
            if (!Version.TryParse(pa[0], out va) || !Version.TryParse(pb[0], out vb)) return false;
            if (va != vb) return va > vb;
            bool aPre = pa.Length > 1 && pa[1].Length > 0;
            bool bPre = pb.Length > 1 && pb[1].Length > 0;
            if (!aPre && bPre) return true;   // 1.2.0 > 1.2.0-pre
            if (aPre && !bPre) return false;  // 1.2.0-pre < 1.2.0
            if (aPre && bPre) return string.Compare(pa[1], pb[1], StringComparison.OrdinalIgnoreCase) > 0;
            return false;
        }

        private void CheckForUpdatesAsync(bool interactive)
        {
            if (_checkingUpdate) return;
            _checkingUpdate = true;
            if (interactive && _lblAdvUpdateVal != null) _lblAdvUpdateVal.Text = "Checking...";
            bool wantPre = _cfg.IncludePrereleases;
            Thread t = new Thread(() =>
            {
                string tag = null, url = null, zipUrl = null, zipName = null, sumsUrl = null, err = null;
                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    string api = wantPre
                        ? ("https://api.github.com/repos/" + DaruRepo + "/releases?per_page=10")
                        : ("https://api.github.com/repos/" + DaruRepo + "/releases/latest");
                    HttpWebRequest req = (HttpWebRequest)WebRequest.Create(api);
                    req.UserAgent = "DaruLauncher/" + AppVersion;
                    req.Accept = "application/vnd.github+json";
                    req.Timeout = 8000;
                    req.ReadWriteTimeout = 8000;
                    using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                    using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        string json = sr.ReadToEnd();
                        Match mt = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"([^\"]+)\"");
                        Match mu = Regex.Match(json, "\"html_url\"\\s*:\\s*\"(https://github\\.com/[^\"]+)\"");
                        Match mz = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"(https://github\\.com/" + Regex.Escape(DaruRepo) + "/releases/download/[^\"]*DaruLauncher-[^\"]*Win64\\.zip)\"");
                        Match ms = Regex.Match(json, "\"browser_download_url\"\\s*:\\s*\"(https://github\\.com/" + Regex.Escape(DaruRepo) + "/releases/download/[^\"]*SHA256SUMS\\.txt)\"");
                        if (mt.Success) tag = mt.Groups[1].Value.Trim();
                        if (mu.Success) url = mu.Groups[1].Value;
                        if (mz.Success) { zipUrl = mz.Groups[1].Value; zipName = Path.GetFileName(new Uri(zipUrl).AbsolutePath); }
                        if (ms.Success) sumsUrl = ms.Groups[1].Value;
                    }
                }
                catch (WebException wex)
                {
                    HttpWebResponse hr = wex.Response as HttpWebResponse;
                    if (hr != null && hr.StatusCode == HttpStatusCode.NotFound) tag = null;
                    else err = wex.Message;
                }
                catch (Exception ex) { err = ex.Message; }

                if (!IsHandleCreated || IsDisposed) { _checkingUpdate = false; return; }
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        _checkingUpdate = false;
                        bool hasUpdate = !string.IsNullOrEmpty(tag) && IsNewerVersion(tag, AppVersion);
                        if (hasUpdate)
                        {
                            _pendingUpdateTag = tag;
                            _pendingUpdateZipUrl = zipUrl ?? "";
                            _pendingUpdateZipName = zipName ?? "";
                            _pendingUpdateSumsUrl = sumsUrl ?? "";
                            if (_lblAdvUpdateVal != null) _lblAdvUpdateVal.Text = tag + " available";
                            if (_btnCheckUpdate != null) _btnCheckUpdate.Text = "Update " + tag;
                            if (_updateBanner != null && _lblUpdateBanner != null)
                            {
                                _lblUpdateBanner.Text = "Daru " + tag + " is available (saves, cache & config stay safe) \u2014 click to update automatically.";
                                _updateBanner.Visible = true;
                            }
                            if (interactive) OnUpdateBannerClicked(url);
                        }
                        else if (err != null)
                        {
                            if (_lblAdvUpdateVal != null) _lblAdvUpdateVal.Text = "v" + AppVersion + " (offline)";
                            if (interactive) MessageBox.Show("Could not check Daru Launcher releases:\n" + err, "Daru \u2014 Updates", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        }
                        else
                        {
                            if (_updateBanner != null) _updateBanner.Visible = false;
                            if (_lblAdvUpdateVal != null) _lblAdvUpdateVal.Text = "v" + AppVersion + " (latest)";
                            if (interactive) MessageBox.Show("You're up to date on Daru Launcher v" + AppVersion + ".", "Daru \u2014 Updates", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                    }));
                }
                catch { _checkingUpdate = false; }
            }) { IsBackground = true };
            t.Start();
        }

        private void OnUpdateBannerClicked(string fallbackUrl = null)
        {
            if (_updatingApp) return;
            if (_activeProc != null && !_activeProc.HasExited)
            {
                MessageBox.Show("Close the running game before updating Daru Launcher.", "Daru \u2014 Update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (string.IsNullOrEmpty(_pendingUpdateZipUrl))
            {
                try { Process.Start(string.IsNullOrEmpty(fallbackUrl) ? DaruReleasesUrl : fallbackUrl); } catch { }
                return;
            }
            DialogResult dr = MessageBox.Show(
                "Download and install Daru " + _pendingUpdateTag + " now?\n\n" +
                "Keeps: saves (data\\), shader cache (cache\\), daru-config.ini, controls.ini, game-dir.txt, and mods\\.\n" +
                "Creates a .bak rollback copy automatically.",
                "Daru \u2014 Auto Update", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (dr == DialogResult.Yes) StartInPlaceUpdate();
        }

        private void StartInPlaceUpdate()
        {
            _updatingApp = true;
            if (_lblUpdateBanner != null) _lblUpdateBanner.Text = "Downloading Daru " + _pendingUpdateTag + "...";
            if (_btnUpdateBannerAction != null) _btnUpdateBannerAction.Enabled = false;
            string zipUrl = _pendingUpdateZipUrl, zipName = _pendingUpdateZipName, sumsUrl = _pendingUpdateSumsUrl, tag = _pendingUpdateTag;
            string root = _larpRoot;
            Thread t = new Thread(() =>
            {
                string err = null, psScript = null;
                try
                {
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    string tmpDir = Path.Combine(root, ".update-tmp");
                    if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, true);
                    Directory.CreateDirectory(tmpDir);
                    string zipPath = Path.Combine(tmpDir, zipName);
                    using (WebClient wc = new WebClient())
                    {
                        wc.Headers.Add("User-Agent", "DaruLauncher/" + AppVersion);
                        wc.DownloadFile(zipUrl, zipPath);
                        if (!string.IsNullOrEmpty(sumsUrl))
                        {
                            string sums = wc.DownloadString(sumsUrl);
                            Match m = Regex.Match(sums, "([0-9a-fA-F]{64})\\s+\\*?" + Regex.Escape(zipName));
                            if (m.Success)
                            {
                                string expected = m.Groups[1].Value.ToLowerInvariant();
                                string actual;
                                using (SHA256 sha = SHA256.Create())
                                using (FileStream fs = File.OpenRead(zipPath))
                                    actual = BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
                                if (actual != expected) throw new InvalidOperationException("SHA-256 mismatch on downloaded update zip.");
                            }
                        }
                    }
                    string bakDir = Path.Combine(root, "update-backup-" + AppVersion);
                    string extractDir = Path.Combine(tmpDir, "unpacked");
                    ZipFile.ExtractToDirectory(zipPath, extractDir);
                    psScript = Path.Combine(tmpDir, "apply-update.ps1");
                    string myExe = Application.ExecutablePath;
                    // Detached swapper checks BOTH DaruLauncher and larp inside install root exited before copying.
                    string script = "$root = '" + root.Replace("'", "''") + "'\r\n" +
                        "$src  = '" + extractDir.Replace("'", "''") + "'\r\n" +
                        "$bak  = '" + bakDir.Replace("'", "''") + "'\r\n" +
                        "$exe  = '" + myExe.Replace("'", "''") + "'\r\n" +
                        "for ($i = 0; $i -lt 40; $i++) {\r\n" +
                        "  $busy = @(Get-Process -Name DaruLauncher,larp -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($root, [StringComparison]::OrdinalIgnoreCase) })\r\n" +
                        "  if ($busy.Count -eq 0) { break }\r\n" +
                        "  Start-Sleep -Milliseconds 500\r\n" +
                        "}\r\n" +
                        "$still = @(Get-Process -Name DaruLauncher,larp -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($root, [StringComparison]::OrdinalIgnoreCase) })\r\n" +
                        "if ($still.Count -gt 0) { exit 2 }\r\n" +
                        "if (Test-Path $bak) { Remove-Item $bak -Recurse -Force }\r\n" +
                        "New-Item -ItemType Directory -Force $bak | Out-Null\r\n" +
                        "foreach ($item in @('DaruLauncher.exe','bin','presets','README.md','LICENSE','CREDITS.md','NOTICE')) {\r\n" +
                        "  $cur = Join-Path $root $item; if (Test-Path $cur) { Copy-Item $cur (Join-Path $bak $item) -Recurse -Force }\r\n" +
                        "  $nw  = Join-Path $src $item;  if (Test-Path $nw)  { Copy-Item $nw $root -Recurse -Force }\r\n" +
                        "}\r\n" +
                        "Start-Process -FilePath $exe\r\n";
                    File.WriteAllText(psScript, script, new UTF8Encoding(false));
                    _cfg.LastUpdateBackupDir = bakDir;
                    SaveConfigSilent();
                }
                catch (Exception ex) { err = ex.Message; }

                if (!IsHandleCreated || IsDisposed) return;
                BeginInvoke(new Action(() =>
                {
                    if (err != null)
                    {
                        _updatingApp = false;
                        if (_btnUpdateBannerAction != null) _btnUpdateBannerAction.Enabled = true;
                        if (_lblUpdateBanner != null) _lblUpdateBanner.Text = "Update failed \u2014 click to retry.";
                        MessageBox.Show("Auto-update failed:\n" + err, "Daru \u2014 Update Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }
                    Process.Start(new ProcessStartInfo { FileName = "powershell.exe", Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + psScript + "\"", CreateNoWindow = true, UseShellExecute = false });
                    Application.Exit();
                }));
            }) { IsBackground = true };
            t.Start();
        }

        private void RollbackLastUpdate()
        {
            string bak = _cfg.LastUpdateBackupDir;
            if (string.IsNullOrEmpty(bak) || !Directory.Exists(bak)) { MessageBox.Show("No update backup folder found.", "Daru \u2014 Rollback", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            if (MessageBox.Show("Restore the previous Daru Launcher & bin\\ from:\n" + bak + "\n\nSaves, cache and settings stay untouched.", "Daru \u2014 Rollback", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            string ps = Path.Combine(_larpRoot, ".rollback-tmp.ps1");
            string script = "$root = '" + _larpRoot.Replace("'", "''") + "'\r\n$bak = '" + bak.Replace("'", "''") + "'\r\n$exe = '" + Application.ExecutablePath.Replace("'", "''") + "'\r\n" +
                "Start-Sleep -Seconds 2\r\n" +
                "foreach ($item in @('DaruLauncher.exe','bin','presets','README.md','LICENSE','CREDITS.md','NOTICE')) {\r\n" +
                "  $b = Join-Path $bak $item; if (Test-Path $b) { Copy-Item $b $root -Recurse -Force }\r\n}\r\n" +
                "Start-Process -FilePath $exe\r\n";
            File.WriteAllText(ps, script, new UTF8Encoding(false));
            Process.Start(new ProcessStartInfo { FileName = "powershell.exe", Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + ps + "\"", CreateNoWindow = true, UseShellExecute = false });
            Application.Exit();
        }

        private void StartRuntimeDownload(bool dlssCore, bool dlssFg, bool fsr, bool xess = false, bool mfgUnlocker = false)
        {
            if (_downloadingRuntimes || (_activeProc != null && !_activeProc.HasExited)) return;
            SetDownloadUiState(true, "Preparing download...");
            Thread t = new Thread(() =>
            {
                string err = null;
                int installed = 0;
                try
                {
                    Action<int, string> report = (pct, msg) =>
                    {
                        if (!IsHandleCreated || IsDisposed) return;
                        try
                        {
                            BeginInvoke(new Action(() =>
                            {
                                int clamped = Math.Max(0, Math.Min(100, pct));
                                _progPreload.Value = clamped;
                                _lblPreloadStat.Text = clamped + "%";
                                _lblHeroStatus.Text = msg;
                            }));
                        }
                        catch { }
                    };
                    installed = RuntimeDownloader.Install(_larpRoot, dlssCore, dlssFg, fsr, xess, mfgUnlocker, report);
                }
                catch (Exception ex) { err = ex.Message; }

                if (!IsHandleCreated || IsDisposed) return;
                try
                {
                    BeginInvoke(new Action(() =>
                    {
                        SetDownloadUiState(false, "");
                        if (err != null)
                        {
                            MessageBox.Show("Download failed:\n" + err, "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                        else
                        {
                            _lblHeroStatus.Text = installed > 0
                                ? string.Format("Installed and verified {0} upscaler file(s).", installed)
                                : "All selected upscaler DLLs are already verified.";
                            MessageBox.Show(
                                installed > 0
                                    ? string.Format("Downloaded and SHA-256 verified {0} file(s) into bin\\.", installed)
                                    : "All selected upscaler DLLs are already present and SHA-256 verified.",
                                "Daru Launcher", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                    }));
                }
                catch { }
            }) { IsBackground = true };
            t.Start();
        }
    }

    static class RuntimeDownloader
    {
        private class FileItem
        {
            public string Url, SubDir, FileName, Sha256;
            public FileItem(string url, string subDir, string fileName, string sha256)
            {
                Url = url; SubDir = subDir; FileName = fileName; Sha256 = sha256;
            }
        }

        private class ZipExtractItem
        {
            public string EntryPath, SubDir, FileName, Sha256;
            public ZipExtractItem(string entryPath, string subDir, string fileName, string sha256)
            {
                EntryPath = entryPath; SubDir = subDir; FileName = fileName; Sha256 = sha256;
            }
        }

        private const string DlssBase = "https://github.com/NVIDIA/DLSS/raw/9981c6350dc58c0ce21f024fd65e31e851c31689";
        private const string FsrBase = "https://github.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK/raw/7539ae8b6568ad29ed78a753404351daf3b5cca7/Kits/FidelityFX";
        private const string StreamlineUrl = "https://github.com/NVIDIA-RTX/Streamline/releases/download/v2.14.16/streamline-sdk-v2.14.16.zip";
        private const string StreamlineZipSha = "32041E51DB0CAB709A271B72A352281B690C2ABBD669A827809401A5DD23956B";
        private const string XessUrl = "https://github.com/intel/xess/releases/download/v3.0.2/XeSS_SDK_3.0.2.zip";
        private const string XessZipSha = "88B8A373F30E33F3558A77A93E634F11B8132FC3047EA1A8EDEEAD32B8471990";
        private const string MfgUnlockerUrl = "https://github.com/dashdogy/MFG-Unlocker/releases/download/v1.7.3/MFGUnlocker-v1.7.3.zip";
        private const string MfgUnlockerZipSha = "004A22747FD00AA0EA906B5D9A6F2F7EF35578631B7F3849DA73CBA811CD1222";

        private static readonly FileItem[] DlssItems = new[]
        {
            new FileItem(DlssBase + "/lib/Windows_x86_64/rel/nvngx_dlss.dll", @"bin\dlss", "nvngx_dlss.dll", "D00B5B0AB29C3CA101B70C3A5ECB3A01B7EF33766A3383A28A18623083E6123E"),
            new FileItem(DlssBase + "/lib/Windows_x86_64/rel/nvngx_dlssd.dll", @"bin\dlss", "nvngx_dlssd.dll", "B49435AE346F227FEAFE7BBE937D88277EA0EE7323975EC06488F377FDB46CEE"),
            new FileItem(DlssBase + "/LICENSE.txt", @"bin\dlss", "LICENSE.txt", "D4216E39EBEF5F9B50A6712EBB37BEEB5379862A67733A9999C651F21592AAF0")
        };

        private static readonly FileItem[] FsrItems = new[]
        {
            new FileItem(FsrBase + "/signedbin/amd_fidelityfx_loader_dx12.dll", @"bin\fsr", "amd_fidelityfx_loader_dx12.dll", "E2191D3C0828BE45EB8AFFD4E3EC0378F2293ADC345B772A7170EDCF3B021ECB"),
            new FileItem(FsrBase + "/signedbin/amd_fidelityfx_upscaler_dx12.dll", @"bin\fsr", "amd_fidelityfx_upscaler_dx12.dll", "AAD4FCCCCB29084A655F9A4F9F613BD22C8C03FB4A0F8840148CC6543B4CCACE"),
            new FileItem(FsrBase + "/signedbin/amd_fidelityfx_framegeneration_dx12.dll", @"bin\fsr", "amd_fidelityfx_framegeneration_dx12.dll", "E6843252F58B0341A0D80F6A20BC0D840643EE95BC48C22CAC08745344577BB6"),
            new FileItem(FsrBase + "/docs/license.md", @"bin\fsr", "LICENSE.md", "32357259B965D6A8001E9E508BA60EDA6034027C5923A7D226FFBAFF813C2BFB")
        };

        private static readonly ZipExtractItem[] StreamlineItems = new[]
        {
            new ZipExtractItem("bin/x64/nvngx_dlssg.dll", @"bin\dlss", "nvngx_dlssg.dll", "8D59D49B36410DD6B62FEF2503A5871D347415BD85D943FA0848563A95DD50C7"),
            new ZipExtractItem("bin/x64/sl.interposer.dll", @"bin\streamline", "sl.interposer.dll", "B1D7395AEBD7B9722841D64DCF7433680020B6A8E421F851C16D5BA0C2182EDF"),
            new ZipExtractItem("bin/x64/sl.common.dll", @"bin\streamline", "sl.common.dll", "38EEA3B4209AFC455636EA372B5933D65FCC13BECEC6C84D101DCFC4D8648F75"),
            new ZipExtractItem("bin/x64/sl.dlss_g.dll", @"bin\streamline", "sl.dlss_g.dll", "3ED9538DF724993BEA8A050195A6A78B9C8C8A566D5B05ADE477AAB3C390E90F"),
            new ZipExtractItem("bin/x64/sl.reflex.dll", @"bin\streamline", "sl.reflex.dll", "443577E869352436FF7EC8F4D9C90418D3E95368436CE219261E0F4F07A38122"),
            new ZipExtractItem("bin/x64/sl.pcl.dll", @"bin\streamline", "sl.pcl.dll", "5698C38E722318681F215C9FE68E45B9BEDD51378ACC699D8EEE26E961E57770"),
            new ZipExtractItem("license.txt", @"bin\streamline", "license.txt", "7B6F23E7D6F3AD6292F9308D2B42CDC3D82AE4E9B2ABB55F230279D83BEDD43D")
        };

        private static readonly ZipExtractItem[] XessItems = new[]
        {
            new ZipExtractItem("bin/libxess.dll", @"bin\xess", "libxess.dll", "251659DD84A3E84DE67C886A4186E01F3ECA49B00641906FE38BB6B807E5D5B7"),
            new ZipExtractItem("bin/libxess_fg.dll", @"bin\xess", "libxess_fg.dll", "EC5E0C65E075570C6EDE72618BB666D0BE0C2E10B2EA9762C0FE8CB8E375AB27"),
            new ZipExtractItem("bin/libxell.dll", @"bin\xess", "libxell.dll", "D2030DCD694FDA8F2EC7E044B13E6DB8F0B56D4BA9113A5EFAD334E3F3DED8C7"),
            new ZipExtractItem("LICENSE.txt", @"bin\xess", "LICENSE.txt", "784BE42C39A4A4D03CF85D88E15E59D75828FCA773CE45B8DBFFFBD7EAF208DF")
        };

        private static readonly ZipExtractItem[] MfgUnlockerItems = new[]
        {
            new ZipExtractItem("MFGUnlocker.dll", @"bin\mfg", "winmm.dll", "AE31D1D40AD47C017E7A61C94B40EE828475EBC544BF4A84711C70B7FA46DB7C")
        };

        public static int Install(string larpRoot, bool dlssCore, bool dlssFg, bool fsr, bool xess, bool mfgUnlocker, Action<int, string> report)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072;
            int updated = 0;

            List<FileItem> directQueue = new List<FileItem>();
            if (dlssCore) directQueue.AddRange(DlssItems);
            if (fsr) directQueue.AddRange(FsrItems);

            List<FileItem> pendingDirect = new List<FileItem>();
            foreach (FileItem item in directQueue)
            {
                string dst = Path.Combine(larpRoot, Path.Combine(item.SubDir, item.FileName));
                if (!MatchesSha256(dst, item.Sha256)) pendingDirect.Add(item);
            }

            List<ZipExtractItem> pendingZip = new List<ZipExtractItem>();
            if (dlssFg)
            {
                foreach (ZipExtractItem item in StreamlineItems)
                {
                    string dst = Path.Combine(larpRoot, Path.Combine(item.SubDir, item.FileName));
                    if (!MatchesSha256(dst, item.Sha256)) pendingZip.Add(item);
                }
            }

            List<ZipExtractItem> pendingXess = new List<ZipExtractItem>();
            if (xess)
            {
                foreach (ZipExtractItem item in XessItems)
                {
                    string dst = Path.Combine(larpRoot, Path.Combine(item.SubDir, item.FileName));
                    if (!MatchesSha256(dst, item.Sha256)) pendingXess.Add(item);
                }
            }

            List<ZipExtractItem> pendingMfg = new List<ZipExtractItem>();
            if (mfgUnlocker)
            {
                foreach (ZipExtractItem item in MfgUnlockerItems)
                {
                    string dst = Path.Combine(larpRoot, Path.Combine(item.SubDir, item.FileName));
                    if (!MatchesSha256(dst, item.Sha256)) pendingMfg.Add(item);
                }
            }

            int totalSteps = pendingDirect.Count + (pendingZip.Count > 0 ? 1 : 0) + (pendingXess.Count > 0 ? 1 : 0) + (pendingMfg.Count > 0 ? 1 : 0);
            if (totalSteps == 0) { report(100, "All selected DLLs verified."); return 0; }

            int stepIdx = 0;
            foreach (FileItem item in pendingDirect)
            {
                string dstDir = Path.Combine(larpRoot, item.SubDir);
                Directory.CreateDirectory(dstDir);
                string dst = Path.Combine(dstDir, item.FileName);
                string tmp = dst + ".download.tmp";
                try
                {
                    int curStep = stepIdx;
                    DownloadAndVerify(item.Url, tmp, item.Sha256, (p, txt) =>
                    {
                        int overall = (int)Math.Round(((curStep + p / 100.0) / totalSteps) * 100.0);
                        report(overall, item.FileName + " " + txt);
                    });
                    if (File.Exists(dst)) File.Delete(dst);
                    File.Move(tmp, dst);
                    updated++;
                }
                finally { SafeDelete(tmp); }
                stepIdx++;
            }

            if (pendingZip.Count > 0)
            {
                string tmpZip = Path.Combine(Path.GetTempPath(), "amer-streamline-" + Guid.NewGuid().ToString("N") + ".zip");
                try
                {
                    int curStep = stepIdx;
                    DownloadAndVerify(StreamlineUrl, tmpZip, StreamlineZipSha, (p, txt) =>
                    {
                        int overall = (int)Math.Round(((curStep + p / 100.0) / totalSteps) * 100.0);
                        report(overall, "Streamline SDK " + txt);
                    });

                    report(98, "Extracting Streamline & nvngx_dlssg.dll...");
                    using (ZipArchive zip = ZipFile.OpenRead(tmpZip))
                    {
                        foreach (ZipExtractItem item in pendingZip)
                        {
                            ZipArchiveEntry entry = zip.Entries.FirstOrDefault(e =>
                                string.Equals(e.FullName.Replace('\\', '/'), item.EntryPath, StringComparison.OrdinalIgnoreCase));
                            if (entry == null) throw new InvalidDataException("Missing archive entry: " + item.EntryPath);

                            string dstDir = Path.Combine(larpRoot, item.SubDir);
                            Directory.CreateDirectory(dstDir);
                            string dst = Path.Combine(dstDir, item.FileName);
                            string tmpFile = dst + ".extract.tmp";
                            try
                            {
                                entry.ExtractToFile(tmpFile, true);
                                string actual = ComputeSha256(tmpFile);
                                if (!string.Equals(actual, item.Sha256, StringComparison.OrdinalIgnoreCase))
                                    throw new InvalidDataException("SHA-256 mismatch for " + item.FileName);
                                if (File.Exists(dst)) File.Delete(dst);
                                File.Move(tmpFile, dst);
                                updated++;
                            }
                            finally { SafeDelete(tmpFile); }
                        }
                    }
                }
                finally { SafeDelete(tmpZip); }
                stepIdx++;
            }

            if (pendingXess.Count > 0)
            {
                string tmpZip = Path.Combine(Path.GetTempPath(), "amer-xess-" + Guid.NewGuid().ToString("N") + ".zip");
                try
                {
                    int curStep = stepIdx;
                    DownloadAndVerify(XessUrl, tmpZip, XessZipSha, (p, txt) =>
                    {
                        int overall = (int)Math.Round(((curStep + p / 100.0) / totalSteps) * 100.0);
                        report(overall, "XeSS SDK 3.0.2 " + txt);
                    });

                    report(98, "Extracting Intel XeSS & XeLL DLLs...");
                    using (ZipArchive zip = ZipFile.OpenRead(tmpZip))
                    {
                        foreach (ZipExtractItem item in pendingXess)
                        {
                            ZipArchiveEntry entry = zip.Entries.FirstOrDefault(e =>
                            {
                                string norm = e.FullName.Replace('\\', '/');
                                return string.Equals(norm, item.EntryPath, StringComparison.OrdinalIgnoreCase)
                                    || norm.EndsWith("/" + item.EntryPath, StringComparison.OrdinalIgnoreCase);
                            });
                            if (entry == null) throw new InvalidDataException("Missing archive entry: " + item.EntryPath);

                            string dstDir = Path.Combine(larpRoot, item.SubDir);
                            Directory.CreateDirectory(dstDir);
                            string dst = Path.Combine(dstDir, item.FileName);
                            string tmpFile = dst + ".extract.tmp";
                            try
                            {
                                entry.ExtractToFile(tmpFile, true);
                                string actual = ComputeSha256(tmpFile);
                                if (!string.Equals(actual, item.Sha256, StringComparison.OrdinalIgnoreCase))
                                    throw new InvalidDataException("SHA-256 mismatch for " + item.FileName);
                                if (File.Exists(dst)) File.Delete(dst);
                                File.Move(tmpFile, dst);
                                updated++;
                            }
                            finally { SafeDelete(tmpFile); }
                        }
                    }
                }
                finally { SafeDelete(tmpZip); }
                stepIdx++;
            }

            if (pendingMfg.Count > 0)
            {
                string tmpZip = Path.Combine(Path.GetTempPath(), "amer-mfg-" + Guid.NewGuid().ToString("N") + ".zip");
                try
                {
                    int curStep = stepIdx;
                    DownloadAndVerify(MfgUnlockerUrl, tmpZip, MfgUnlockerZipSha, (p, txt) =>
                    {
                        int overall = (int)Math.Round(((curStep + p / 100.0) / totalSteps) * 100.0);
                        report(overall, "MFG Unlocker v1.7.3 " + txt);
                    });

                    report(98, "Extracting Universal MFG Unlocker (winmm.dll)...");
                    using (ZipArchive zip = ZipFile.OpenRead(tmpZip))
                    {
                        foreach (ZipExtractItem item in pendingMfg)
                        {
                            ZipArchiveEntry entry = zip.Entries.FirstOrDefault(e =>
                            {
                                string norm = e.FullName.Replace('\\', '/');
                                return string.Equals(norm, item.EntryPath, StringComparison.OrdinalIgnoreCase)
                                    || norm.EndsWith("/" + item.EntryPath, StringComparison.OrdinalIgnoreCase);
                            });
                            if (entry == null) throw new InvalidDataException("Missing archive entry: " + item.EntryPath);

                            string dstDir = Path.Combine(larpRoot, item.SubDir);
                            Directory.CreateDirectory(dstDir);
                            string dst = Path.Combine(dstDir, item.FileName);
                            string tmpFile = dst + ".extract.tmp";
                            try
                            {
                                entry.ExtractToFile(tmpFile, true);
                                string actual = ComputeSha256(tmpFile);
                                if (!string.Equals(actual, item.Sha256, StringComparison.OrdinalIgnoreCase))
                                    throw new InvalidDataException("SHA-256 mismatch for " + item.FileName);
                                if (File.Exists(dst)) File.Delete(dst);
                                File.Move(tmpFile, dst);
                                updated++;
                            }
                            finally { SafeDelete(tmpFile); }
                        }
                    }
                }
                finally { SafeDelete(tmpZip); }
            }

            report(100, "Verified.");
            return updated;
        }

        private static void DownloadAndVerify(string url, string destPath, string expectedSha256, Action<int, string> onProgress)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.UserAgent = "Daru-Launcher/1.0";
            req.AllowAutoRedirect = true;
            req.Timeout = 30000;
            req.ReadWriteTimeout = 30000;

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (Stream input = resp.GetResponseStream())
            using (FileStream output = new FileStream(destPath, FileMode.Create, FileAccess.Write, FileShare.None, 65536))
            {
                long total = resp.ContentLength;
                byte[] buf = new byte[65536];
                long received = 0;
                int lastPct = -1;
                long lastTick = 0;
                int read;
                while ((read = input.Read(buf, 0, buf.Length)) > 0)
                {
                    output.Write(buf, 0, read);
                    received += read;
                    long now = Environment.TickCount;
                    int pct = total > 0 ? (int)Math.Min(99, (received * 100L) / total) : 50;
                    if (pct != lastPct || (now - lastTick) >= 150)
                    {
                        lastPct = pct;
                        lastTick = now;
                        string detail = total > 0
                            ? string.Format(CultureInfo.InvariantCulture, "({0:F1} / {1:F1} MB)", received / 1048576.0, total / 1048576.0)
                            : string.Format(CultureInfo.InvariantCulture, "({0:F1} MB)", received / 1048576.0);
                        onProgress(pct, detail);
                    }
                }
            }

            onProgress(99, "Verifying SHA-256...");
            string actual = ComputeSha256(destPath);
            if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("SHA-256 mismatch for " + Path.GetFileName(destPath) + "\nExpected: " + expectedSha256 + "\nActual: " + actual);
        }

        private static bool MatchesSha256(string path, string expected)
        {
            if (!File.Exists(path)) return false;
            try { return string.Equals(ComputeSha256(path), expected, StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        private static string ComputeSha256(string path)
        {
            using (SHA256 sha = SHA256.Create())
            using (FileStream fs = File.OpenRead(path))
            {
                byte[] hash = sha.ComputeHash(fs);
                return BitConverter.ToString(hash).Replace("-", "");
            }
        }

        private static void SafeDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }
    }

}
