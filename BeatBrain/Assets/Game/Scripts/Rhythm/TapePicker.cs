using System;
using System.Runtime.InteropServices;

namespace BeatBrain
{
    internal static class TapePicker
    {
        internal static string Open()
        {
#if UNITY_EDITOR
            return UnityEditor.EditorUtility.OpenFilePanelWithFilters("Выбрать кассету", "",
                new[] { "MP3, WAV", "mp3,wav" });
#elif UNITY_STANDALONE_WIN
            const int capacity = 32768;
            var dialog = new OpenFileName
            {
                size = Marshal.SizeOf<OpenFileName>(), owner = GetActiveWindow(),
                file = Marshal.AllocHGlobal(capacity * 2), maxFile = capacity, filterIndex = 1,
                filter = Marshal.StringToHGlobalUni("Audio (*.mp3, *.wav)\0*.mp3;*.wav\0\0"),
                title = "BEAT//BRAiN   /   MP3, WAV",
                flags = 0x00001000 | 0x00000800 | 0x00000008 | 0x00000004
            };
            try
            {
                Marshal.WriteInt16(dialog.file, 0);
                return GetOpenFileNameW(ref dialog) ? Marshal.PtrToStringUni(dialog.file) : null;
            }
            finally
            {
                Marshal.FreeHGlobal(dialog.file);
                Marshal.FreeHGlobal(dialog.filter);
            }
#else
            return null;
#endif
        }

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OpenFileName
        {
            public int size;
            public IntPtr owner, instance;
            public IntPtr filter;
            public IntPtr customFilter;
            public int maxCustomFilter, filterIndex;
            public IntPtr file;
            public int maxFile;
            public IntPtr fileTitle;
            public int maxFileTitle;
            public string directory, title;
            public int flags;
            public ushort fileOffset, extensionOffset;
            public IntPtr defaultExtension, data, hook, template, reserved;
            public int reservedSize, extendedFlags;
        }

        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern bool GetOpenFileNameW(ref OpenFileName dialog);

        [DllImport("user32.dll")]
        static extern IntPtr GetActiveWindow();
#endif
    }
}
