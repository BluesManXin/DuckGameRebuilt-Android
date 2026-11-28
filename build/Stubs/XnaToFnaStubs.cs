using System;
using System.Collections.Generic;
using System.Reflection;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Android has no mod loading. These stubs replace the desktop XnaToFna /
// MonoMod layer, which is only used to rewrite .NET Framework mod assemblies.
namespace XnaToFna
{
    public static class XnaToFnaHelper
    {
        public static string FixPath(string path) => path?.Replace('\\', '/');
        public static string GetActualCaseForFileName(string path, bool ignoreCase = false) => path;
        public static string GetPathAfterUserHome(string path) => path;
        public static void Log(string text) { }
        public static int MaximumGamepadCount = 8;
    }

    public class XnaToFnaMapping
    {
        public string From;
        public string To;
        public XnaToFnaMapping() { }
        public XnaToFnaMapping(string from, string to) { From = from; To = to; }
    }

    public class XnaToFnaUtil : IDisposable
    {
        public static Version RemapVersion = new Version(1, 0, 0, 0);
        public static Assembly ThisAssembly => typeof(XnaToFnaUtil).Assembly;

        public List<XnaToFnaMapping> Mappings { get; } = new List<XnaToFnaMapping>();
        public XnaToFnaModder Modder { get; } = new XnaToFnaModder();

        public XnaToFnaUtil() { }
        public XnaToFnaUtil(string path) { }

        public void ScanPath(string path) { }
        public void RelinkAll() { }
        public Assembly RelinkToAssemblyToFile(ModuleDefinition module, string path) => null;
        public void Dispose() { }
    }

    public class XnaToFnaModder
    {
        public DefaultAssemblyResolver AssemblyResolver { get; } = new DefaultAssemblyResolver();
        public ReaderParameters GenReaderParameters(bool readWrite) => new ReaderParameters
        {
            ReadWrite = readWrite,
            ReadingMode = ReadingMode.Deferred
        };
    }
}

namespace XnaToFna.ProxyDInput
{
    public class DInputState
    {
        public float leftX, leftY, leftZ, rightX, rightY, rightZ, slider1, slider2;
        public bool left, right, up, down;
        public List<bool> buttons = new List<bool>();
        internal bool connected;
    }

    public static class DInput
    {
        public static bool IsConnected(int player) => false;
        public static bool IsXInput(int player) => false;
        public static string GetProductName(int player) => "Android Controller " + (player + 1);
        public static string GetProductGUID(int player) => "";
        public static DInputState GetState(int player) => new DInputState();
    }
}

namespace MonoMod.Utils
{
    public static class MonoModExt
    {
        public static ModuleDefinition ReadModule(string path, ReaderParameters parameters) =>
            ModuleDefinition.ReadModule(path, parameters);
    }
}

// Original XnaToFna helper used by the desktop mod relinker.
public class really
{
    public AssemblyName name;
    public bool ScanPath(XnaToFna.XnaToFnaMapping mapping) => false;
}
