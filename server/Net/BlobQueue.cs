// Adapted from AC2RE (https://github.com/tfarley/AC2RE), MIT License, Copyright (c) 2022 tfarley.
using System.Diagnostics.CodeAnalysis;
using AC2RE.Definitions;

namespace MODAC2.Server;

/// <summary>Reassembles fragments and hands complete messages out in sequence order.</summary>
internal sealed class BlobQueue
{
    private readonly Dictionary<NetBlobId, NetBlob> _partial = new();
    private readonly PriorityQueue<NetBlob, ulong> _complete = new();
    private uint _nextSeq;

    public void Add(NetBlobFrag frag)
    {
        if (frag.fragCount == 1)
        {
            Finish(new NetBlob(frag));
            return;
        }

        if (_partial.TryGetValue(frag.blobId, out var blob))
            blob.addFragment(frag);
        else
            _partial[frag.blobId] = blob = new NetBlob(frag);

        if (blob.payload is not null)
        {
            Finish(blob);
            _partial.Remove(blob.blobId);
        }
    }

    private void Finish(NetBlob blob) => _complete.Enqueue(blob, blob.blobId.sequenceId);

    public bool TryDequeue([NotNullWhen(true)] out NetBlob? result)
    {
        while (_complete.TryPeek(out var next, out _))
        {
            if (next.blobId.sequenceId > _nextSeq) break;
            _complete.Dequeue();
            if (next.blobId.sequenceId < _nextSeq) continue; // duplicate
            _nextSeq++;
            result = next;
            return true;
        }
        result = null;
        return false;
    }
}
