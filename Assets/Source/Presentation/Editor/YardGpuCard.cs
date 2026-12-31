using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace SpaceJunkyard.Presentation.Editor
{
    // Reads the list of graphics cards from Windows without opening one. A laptop often has a weak card beside the strong one,
    // and their order can change with a restart.
    internal static class YardGpuCard
    {
        private const int Megabyte = 1 << 20;

        // The bake is only paced for the card with the most memory of its own.
        internal static void Require()
        {
            var strongest = Strongest();
            Debug.Log($"Yard bake on {SystemInfo.graphicsDeviceName}. Strongest card: {strongest.Name}, {(ulong)strongest.VideoMemory / Megabyte} MB.");
            if (SystemInfo.graphicsDeviceVendorID != strongest.Vendor || SystemInfo.graphicsDeviceID != strongest.Device)
            {
                throw new NotSupportedException($"Wrong graphics card: Unity runs on {SystemInfo.graphicsDeviceName}, the yard bakes on " +
                    $"{strongest.Name}. Start Unity with another -force-device-index. Nothing was sent to the card.");
            }
        }

        private static CardInfo Strongest()
        {
            var id = typeof(ICardList).GUID;
            Marshal.ThrowExceptionForHR(CreateDXGIFactory1(ref id, out var list));
            var best = new CardInfo();
            for (uint i = 0; list.EnumAdapters(i, out var card) >= 0; ++i)
            {
                Marshal.ThrowExceptionForHR(card.GetDesc(out var info));
                if (i == 0 || (ulong)info.VideoMemory > (ulong)best.VideoMemory)
                {
                    best = info;
                }
                Marshal.ReleaseComObject(card);
            }
            Marshal.ReleaseComObject(list);
            return best;
        }

        [DllImport("dxgi.dll")]
        private static extern int CreateDXGIFactory1(ref Guid id, out ICardList list);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct CardInfo
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            internal string Name;
            internal int Vendor, Device, Subsystem, Revision;
            internal UIntPtr VideoMemory, SystemMemory, SharedMemory;
            internal long Luid;
        }

        // IDXGIFactory1. The methods before the used one only hold their places.
        [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ICardList
        {
            void SetPrivateData();
            void SetPrivateDataInterface();
            void GetPrivateData();
            void GetParent();
            [PreserveSig]
            int EnumAdapters(uint index, out ICard card);
        }

        // IDXGIAdapter.
        [ComImport, Guid("2411e7e1-12ac-4ccf-bd14-9798e8534dc0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ICard
        {
            void SetPrivateData();
            void SetPrivateDataInterface();
            void GetPrivateData();
            void GetParent();
            void EnumOutputs();
            [PreserveSig]
            int GetDesc(out CardInfo info);
        }
    }
}
