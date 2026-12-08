extern alias shipped;

using System;
using System.Collections.Generic;
using IAFahim.Memory.Allocators;
using Unity.Collections;
using Ledger = IAFahim.Memory.Allocators.AllocatorManager;
using Shipped = shipped::IAFahim.Memory.Allocators.MemoryAllocator;
using ShippedAllocator = shipped::Unity.Collections.Allocator;

internal static unsafe class Program
{
    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }

    private static void ShippedLifecycle()
    {
        var owner = new Shipped(ShippedAllocator.Persistent);
        try
        {
            Require(owner.Allocator == ShippedAllocator.Persistent, "allocator label");
            foreach (int size in new[] { 0, 1, 8, 9, 16, 17, 257, 4097 })
            {
                var pointers = new nint[size];
                for (int i = 0; i < size; i++)
                {
                    var p = owner.Create<long>(2);
                    p[0] = i;
                    p[1] = ~i;
                    pointers[i] = (nint)p;
                }
                for (int i = 0; i < size; i++)
                {
                    var p = (long*)pointers[i];
                    Require(p[0] == i && p[1] == ~i, "overlapping allocation");
                }
                owner.FreeAll();
                owner.FreeAll();
            }
            foreach (int requested in new[] { 1, 15, 16, 17, 32, 33 })
            {
                var list = owner.CreateList<int>(requested);
                int capacity = 16;
                while (capacity < requested) capacity *= 2;
                Require(list.IsCreated && list.Length == 0 && list.Capacity == capacity, "list capacity");
                for (int i = 0; i < capacity; i++) list.Add(i);
                for (int i = 0; i < capacity; i++) Require(list[i] == i, "list content");
            }
        }
        finally { owner.Dispose(); }
        Console.WriteLine("PASS shipped lifecycle");
    }

    private static void TrackedLifecycle()
    {
        var first = new MemoryAllocator(Allocator.Persistent);
        var second = new MemoryAllocator(Allocator.Persistent);
        for (int count = 1; count <= 1024; count *= 2)
        {
            var keeper = second.Create<int>();
            *keeper = count;
            for (int i = 0; i < count; i++) first.Allocate(4, 4, 1 + (i & 3));
            Require(Ledger.Live.Count == count + 1, "allocation oracle");
            first.FreeAll();
            first.FreeAll();
            Require(Ledger.Live.SetEquals(new[] { (nint)keeper }) && *keeper == count, "free scope");
            second.FreeAll();
            Require(Ledger.Live.Count == 0, "not all blocks freed");
        }
        first.Create<int>();
        first.Dispose();
        second.Dispose();
        Require(Ledger.Live.Count == 0, "dispose leak");
        Console.WriteLine("PASS source-linked free accounting");
    }

    private static void Main()
    {
        ShippedLifecycle();
        TrackedLifecycle();
    }
}

namespace IAFahim.Memory.Allocators
{
    internal static unsafe class AllocatorManager
    {
        internal static readonly HashSet<nint> Live = new();

        internal static void* Allocate(Allocator allocator, int size, int alignment, int items)
        {
            void* p = Unity.Collections.AllocatorManager.Allocate(allocator, size, alignment, items);
            if (p == null || !Live.Add((nint)p)) throw new InvalidOperationException("duplicate allocation");
            return p;
        }

        internal static void Free(Allocator allocator, void* p)
        {
            if (!Live.Remove((nint)p)) throw new InvalidOperationException("untracked free");
            Unity.Collections.AllocatorManager.Free(allocator, p);
        }
    }
}
