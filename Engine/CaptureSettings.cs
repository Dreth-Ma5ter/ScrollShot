using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Windows.Input;
using ScrollShot.Native;

namespace ScrollShot.Engine
{
    public enum ScrollSpeedPreset
    {
        Slow,
        Normal,
        Fast
    }

    public enum ScrollInputMode
    {
        MouseWheel,
        PageDown
    }

    [DataContract]
    public sealed class HotkeyBinding
    {
        [DataMember] public uint Modifiers { get; set; }
        [DataMember] public uint VirtualKey { get; set; }

        public HotkeyBinding() { }

        public HotkeyBinding(uint modifiers, uint virtualKey)
        {
            Modifiers = modifiers;
            VirtualKey = virtualKey;
        }

        public bool IsEnabled { get { return VirtualKey != 0; } }

        public string FormatDisplay()
        {
            if (VirtualKey == 0) return "None";

            List<string> parts = new List<string>();
            if ((Modifiers & Win32.MOD_CONTROL) != 0) parts.Add("Ctrl");
            if ((Modifiers & Win32.MOD_ALT) != 0) parts.Add("Alt");
            if ((Modifiers & Win32.MOD_SHIFT) != 0) parts.Add("Shift");
            if ((Modifiers & Win32.MOD_WIN) != 0) parts.Add("Win");

            Key key = KeyInterop.KeyFromVirtualKey((int)VirtualKey);
            string keyName;
            if (key == Key.Escape) keyName = "Esc";
            else if (key == Key.Next) keyName = "PgDn";
            else if (key == Key.Prior) keyName = "PgUp";
            else if (key == Key.Snapshot) keyName = "PrtSc";
            else if (key == Key.Return) keyName = "Enter";
            else if (key == Key.Back) keyName = "Backspace";
            else if (key >= Key.D0 && key <= Key.D9) keyName = ((char)('0' + (key - Key.D0))).ToString();
            else keyName = key.ToString();

            parts.Add(keyName);
            return string.Join("+", parts);
        }

        public HotkeyBinding Clone()
        {
            return new HotkeyBinding(Modifiers, VirtualKey);
        }

        public bool Matches(HotkeyBinding other)
        {
            return other != null && IsEnabled && other.IsEnabled &&
                   Modifiers == other.Modifiers && VirtualKey == other.VirtualKey;
        }
    }

    [DataContract]
    public sealed class CaptureSettings
    {
        [DataMember] public string ThemeName { get; set; }
        [DataMember] public ScrollSpeedPreset ScrollSpeed { get; set; }
        [DataMember] public ScrollInputMode ScrollInput { get; set; }
        [DataMember] public int StartDelaySeconds { get; set; }
        [DataMember] public string OutputFormat { get; set; }
        [DataMember] public bool AutoCopyToClipboard { get; set; }
        [DataMember] public bool AutoSave { get; set; }
        [DataMember] public bool ScrollToTopFirst { get; set; }
        [DataMember] public int MaxFrames { get; set; }
        [DataMember] public string OutputFolder { get; set; }
        [DataMember] public HotkeyBinding RegionHotkey { get; set; }
        [DataMember] public HotkeyBinding WindowHotkey { get; set; }
        [DataMember] public HotkeyBinding StopHotkey { get; set; }

        public CaptureSettings()
        {
            ThemeName = "GTA 6";
            ScrollSpeed = ScrollSpeedPreset.Normal;
            ScrollInput = ScrollInputMode.MouseWheel;
            StartDelaySeconds = 0;
            OutputFormat = "png";
            AutoCopyToClipboard = true;
            AutoSave = true;
            ScrollToTopFirst = false;
            MaxFrames = 80;
            OutputFolder = GetDefaultOutputFolder();
            RegionHotkey = DefaultRegionHotkey();
            WindowHotkey = DefaultWindowHotkey();
            StopHotkey = DefaultStopHotkey();
        }

        public static HotkeyBinding DefaultRegionHotkey()
        {
            return new HotkeyBinding(Win32.MOD_CONTROL | Win32.MOD_SHIFT, Win32.VK_S);
        }

        public static HotkeyBinding DefaultWindowHotkey()
        {
            return new HotkeyBinding(Win32.MOD_CONTROL | Win32.MOD_SHIFT, Win32.VK_W);
        }

        public static HotkeyBinding DefaultStopHotkey()
        {
            return new HotkeyBinding(0, Win32.VK_ESCAPE);
        }

        public static string GetDefaultOutputFolder()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "ScrollShot");
        }

        private static string SettingsFilePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ScrollShot",
                    "settings.json");
            }
        }

        public static CaptureSettings Load()
        {
            try
            {
                if (File.Exists(SettingsFilePath))
                {
                    DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(CaptureSettings));
                    using (FileStream fs = new FileStream(SettingsFilePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    {
                        CaptureSettings loaded = serializer.ReadObject(fs) as CaptureSettings;
                        if (loaded != null)
                        {
                            if (string.IsNullOrWhiteSpace(loaded.OutputFolder))
                                loaded.OutputFolder = GetDefaultOutputFolder();
                            if (string.IsNullOrWhiteSpace(loaded.ThemeName))
                                loaded.ThemeName = "GTA 6";
                            if (string.IsNullOrWhiteSpace(loaded.OutputFormat))
                                loaded.OutputFormat = "png";
                            if (loaded.MaxFrames <= 0)
                                loaded.MaxFrames = 80;
                            if (loaded.RegionHotkey == null)
                                loaded.RegionHotkey = DefaultRegionHotkey();
                            if (loaded.WindowHotkey == null)
                                loaded.WindowHotkey = DefaultWindowHotkey();
                            if (loaded.StopHotkey == null)
                                loaded.StopHotkey = DefaultStopHotkey();
                            return loaded;
                        }
                    }
                }
            }
            catch
            {
            }
            return new CaptureSettings();
        }

        public void Save()
        {
            try
            {
                string dir = Path.GetDirectoryName(SettingsFilePath);
                Directory.CreateDirectory(dir);
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(CaptureSettings));
                using (FileStream fs = new FileStream(SettingsFilePath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    serializer.WriteObject(fs, this);
                }
            }
            catch
            {
            }
        }
    }
}
