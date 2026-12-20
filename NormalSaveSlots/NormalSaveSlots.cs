using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using BepInEx;
using BepInEx.Unity.IL2CPP;

namespace Mystia.NormalSlots;

[BepInPlugin("local.mystia.normal-save-slots", "Normal Save Slots", "1.0.0")]
[BepInDependency("MetaMystia", BepInDependency.DependencyFlags.SoftDependency)]
public sealed class SlotsPlugin : BasePlugin
{
    public override void Load()
    {
        try
        {
            using var process = Process.GetCurrentProcess();
            foreach (ProcessModule module in process.Modules)
            {
                if (!string.Equals(module.ModuleName, "GameAssembly.dll", StringComparison.OrdinalIgnoreCase))
                    continue;
                NormalMenu.Apply(module.FileName, module.BaseAddress);
                Log.LogInfo("Normal save menu: 15 -> 20 (two comparisons verified).");
                return;
            }
            Log.LogWarning("Inactive: GameAssembly.dll not loaded.");
        }
        catch (Exception e)
        {
            Log.LogError("Normal save menu extension not enabled: " + e.Message);
        }
    }
}

internal static class NormalMenu
{
    // ResultSceneSavePannel.<OnPanelOpenAsync>d__14.MoveNext, Steam build 23158340.
    private const string ImageHash = "91CE5AE3DAD5DA07DFED63BAB4C9E454F67B6E50F9A6E8EC498EF9B0B806A789";
    private const string BodyHash = "741F080E19F1F2642F3F7746BDFCF588BFBE2BA217A43F5C73CBCA273E4F2444";
    private const int Start = 0x570080, Size = 0xC3F;
    private const int First = 0x5702D3 - Start, Second = 0x5707B9 - Start;

    internal static void Apply(string imagePath, IntPtr imageBase)
    {
        using var sha = SHA256.Create();
        using var file = File.OpenRead(imagePath);
        if (Convert.ToHexString(sha.ComputeHash(file)) != ImageHash)
            throw new InvalidOperationException("Unsupported game build; no changes.");

        var start = imageBase + Start;
        var original = new byte[Size];
        Marshal.Copy(start, original, 0, Size);
        if (Convert.ToHexString(sha.ComputeHash(original)) != BodyHash)
            throw new InvalidOperationException("Save menu already modified or incompatible; no changes.");

        // Both operands share one code page. Never patch the file or a different process.
        var p = start + First;
        var len = (UIntPtr)(Second - First + 1);
        if (!VirtualProtect(p, len, 0x40, out uint protection))
            throw new Win32Exception();
        try
        {
            Marshal.WriteByte(start, First, 20);
            Marshal.WriteByte(start, Second, 20);
            if (!FlushInstructionCache(new IntPtr(-1), p, len) ||
                Marshal.ReadByte(start, First) != 20 || Marshal.ReadByte(start, Second) != 20)
                throw new InvalidOperationException("Verification failed; restored original limits.");
        }
        catch
        {
            Marshal.WriteByte(start, First, original[First]);
            Marshal.WriteByte(start, Second, original[Second]);
            FlushInstructionCache(new IntPtr(-1), p, len);
            throw;
        }
        finally
        {
            if (!VirtualProtect(p, len, protection, out _))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not restore page protection. Restart the game.");
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool VirtualProtect(IntPtr p, UIntPtr size, uint protection, out uint old);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FlushInstructionCache(IntPtr process, IntPtr p, UIntPtr size);
}
