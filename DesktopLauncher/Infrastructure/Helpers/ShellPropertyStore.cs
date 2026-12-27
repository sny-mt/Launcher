using System;
using System.Runtime.InteropServices;

namespace DesktopLauncher.Infrastructure.Helpers
{
    /// <summary>
    /// シェルのプロパティの識別子
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal struct ShellPropertyKey
    {
        public ShellPropertyKey(string formatId, uint propertyId)
        {
            FormatId = new Guid(formatId);
            PropertyId = propertyId;
        }

        public Guid FormatId;
        public uint PropertyId;

        public static readonly ShellPropertyKey LinkTargetPath = new("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25", 2);
        public static readonly ShellPropertyKey LinkArguments = new("436F2667-14E2-4FEB-B30A-146C53B5B674", 100);
        public static readonly ShellPropertyKey AppUserModelId = new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3", 5);
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ShellPropertyValue
    {
        public ushort Type;
        public ushort Reserved1;
        public ushort Reserved2;
        public ushort Reserved3;
        public IntPtr Pointer;
        public IntPtr Extra;
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IShellPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index, out ShellPropertyKey key);
        [PreserveSig] int GetValue(ref ShellPropertyKey key, out ShellPropertyValue value);
    }

    internal static class ShellPropertyStoreExtensions
    {
        private const ushort VT_LPWSTR = 31;

        [DllImport("ole32.dll")]
        private static extern int PropVariantClear(ref ShellPropertyValue value);

        /// <summary>
        /// 文字列のプロパティを取得する（値がない場合はnull）
        /// </summary>
        public static string? GetText(this IShellPropertyStore store, ShellPropertyKey key)
        {
            if (store.GetValue(ref key, out var value) != 0) return null;

            try
            {
                return value.Type == VT_LPWSTR ? Marshal.PtrToStringUni(value.Pointer) : null;
            }
            finally
            {
                PropVariantClear(ref value);
            }
        }
    }
}
