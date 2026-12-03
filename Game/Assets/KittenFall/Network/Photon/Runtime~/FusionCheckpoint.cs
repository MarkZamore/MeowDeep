using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;

namespace MeowDeep.Cloud
{
    // The host writes these pages for cloud migration and grants admitted peers explicit replication interest.
    public sealed class FusionCheckpoint : NetworkBehaviour
    {
        public const int PageBytes = 1024;
        [Networked] public int Page { get; set; }
        [Networked] public int Revision { get; set; }
        [Networked] public int TotalBytes { get; set; }
        [Networked, Capacity(PageBytes / 4)] NetworkArray<uint> Words => default;

        byte[] pending;
        int pendingPage, pendingRevision;

        public void Stage(byte[] data, int page, int revision)
        {
            pending = data;
            pendingPage = page;
            pendingRevision = revision;
        }

        public override void FixedUpdateNetwork()
        {
            if (pending == null || !Object.HasStateAuthority) return;
            Page = pendingPage;
            Revision = pendingRevision;
            TotalBytes = pending.Length;
            int offset = Page * PageBytes;
            int count = Math.Min(PageBytes, TotalBytes - offset);
            for (int i = 0; i < count; i += 4)
            {
                uint word = 0;
                for (int b = 0; b < 4 && i + b < count; b++)
                    word |= (uint)pending[offset + i + b] << (8 * b);
                Words.Set(i / 4, word);
            }
            pending = null;
        }

        public static RadioPacket Read(IEnumerable<NetworkObject> objects, out int revision)
        {
            var pages = new Dictionary<int, FusionCheckpoint>();
            foreach (var obj in objects)
                if (obj.TryGetBehaviour<FusionCheckpoint>(out var part) && part.TotalBytes > 0)
                    pages.Add(part.Page, part);
            revision = -1;
            if (!pages.TryGetValue(0, out var first)) return default;
            if (first.TotalBytes > FusionPacket.MaxBytes) throw new InvalidOperationException("Слишком большой снимок Fusion.");
            revision = first.Revision;
            var result = new byte[first.TotalBytes];
            for (int offset = 0; offset < result.Length; offset += PageBytes)
            {
                if (!pages.TryGetValue(offset / PageBytes, out var page) ||
                    page.Revision != first.Revision || page.TotalBytes != result.Length)
                    throw new InvalidOperationException("Снимок Fusion получен не полностью.");
                int count = Math.Min(PageBytes, result.Length - offset);
                for (int i = 0; i < count; i++)
                    result[offset + i] = (byte)(page.Words[i / 4] >> (8 * (i % 4)));
            }
            if (!FusionPacket.TryRead(result, out var packet) || packet.op != RadioOp.Snapshot)
                throw new InvalidOperationException("Некорректный снимок забега Fusion.");
            return packet;
        }

    }
}
