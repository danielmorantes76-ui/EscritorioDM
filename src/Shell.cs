// Interfaces del shell de Windows: carpetas virtuales y accesos directos.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace EscritorioDM
{
    static class Shell
    {
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string n, IntPtr bc, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IShellItem2 f);

        [ComImport, Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IShellItem2
        {
            [PreserveSig] int BindToHandler(IntPtr bc, ref Guid bhid, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out IEnumShellItems o);
            void GetParent_();
            [PreserveSig] int GetDisplayName(uint sigdn, out IntPtr nombre);
            void GetAttributes_();
            void Compare_();
            void GetPropertyStore_();
            void GetPropertyStoreWithCreateObject_();
            void GetPropertyStoreForKeys_();
            void GetPropertyDescriptionList_();
            void Update_();
            void GetProperty_();
            void GetCLSID_();
            void GetFileTime_();
            void GetInt32_();
            [PreserveSig] int GetString(ref Nativo.PROPERTYKEY k, out IntPtr s);
        }

        [ComImport, Guid("70629033-E363-4A28-A567-0DB78006E6D7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IEnumShellItems
        {
            [PreserveSig] int Next(uint n, [MarshalAs(UnmanagedType.Interface)] out IShellItem2 it, out uint leidos);
        }

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class ShellLink { }

        [ComImport, Guid("000214F9-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW { [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder f, int n, IntPtr fd, uint flags); }

        static string Tomar(int hr, IntPtr p)
        {
            if (hr != 0 || p == IntPtr.Zero) return null;
            string s = Marshal.PtrToStringUni(p);
            Marshal.FreeCoTaskMem(p);
            return s;
        }

        public static string Nombre(IShellItem2 it, uint forma) { IntPtr p; int hr = it.GetDisplayName(forma, out p); return Tomar(hr, p); }

        public static string Destino(IShellItem2 it)
        {
            Nativo.PROPERTYKEY k = new Nativo.PROPERTYKEY { f = new Guid("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), id = 2 };
            IntPtr p;
            int hr = it.GetString(ref k, out p);
            return Tomar(hr, p);
        }

        public static IEnumerable<IShellItem2> Enumerar(string carpeta)
        {
            Guid iid = typeof(IShellItem2).GUID, bhid = new Guid("94F60519-2850-4924-AA5A-D15E84868039"), ie = typeof(IEnumShellItems).GUID;
            IShellItem2 c, it;
            IEnumShellItems en;
            uint n;
            if (SHCreateItemFromParsingName(carpeta, IntPtr.Zero, ref iid, out c) != 0 || c == null) yield break;
            if (c.BindToHandler(IntPtr.Zero, ref bhid, ref ie, out en) != 0 || en == null) yield break;
            while (en.Next(1, out it, out n) == 0 && n == 1)
            {
                yield return it;
                Marshal.ReleaseComObject(it);
            }
            Marshal.ReleaseComObject(en);
            Marshal.ReleaseComObject(c);
        }

        [DllImport("shell32.dll")] static extern int SHGetIDListFromObject([MarshalAs(UnmanagedType.IUnknown)] object o, out IntPtr pidl);
        public static IntPtr Pidl(IShellItem2 it) { IntPtr p; return SHGetIDListFromObject(it, out p) == 0 ? p : IntPtr.Zero; }

        // Propiedades de la papelera: 2 = carpeta original, 3 = fecha en que se eliminó.
        public static string Origen(IShellItem2 it)
        {
            Nativo.PROPERTYKEY k = new Nativo.PROPERTYKEY { f = new Guid("9B174B33-40FF-11D2-A27E-00C04FC30871"), id = 2 };
            IntPtr p;
            int hr = it.GetString(ref k, out p);
            return Tomar(hr, p);
        }

        public static string DestinoLnk(string ruta)
        {
            object l = new ShellLink();
            try
            {
                ((IPersistFile)l).Load(ruta, 0);
                StringBuilder s = new StringBuilder(1024);
                ((IShellLinkW)l).GetPath(s, s.Capacity, IntPtr.Zero, 0);
                return s.ToString();
            }
            finally { Marshal.ReleaseComObject(l); }
        }
    }
}
