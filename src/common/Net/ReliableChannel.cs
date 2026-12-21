namespace TeamBonk.Common.Net
{
    /// <summary>
    /// Sequence, acknowledge, replay. LiteNetLib already orders and retransmits on a live link; this survives the link itself
    /// dying, so one-shot events (a level-up, a boss death) are neither lost nor applied twice across a reconnect.
    /// </summary>
    public sealed class ReliableChannel
    {
        /// <summary>A peer this far behind is not coming back in a playable state.</summary>
        public const int MaxBufferedBytes = 16 * 1024 * 1024;

        private readonly Queue<(uint Seq, byte[] Frame)> unacked = new();
        private uint nextSeq = 1;
        private int bufferedBytes;

        public uint LastReceived { get; private set; }
        public uint LastAckSent { get; private set; }
        public int Pending => unacked.Count;
        public bool Overflowed => bufferedBytes > MaxBufferedBytes;

        /// <summary>Frames the payload and keeps it until the other side acknowledges it.</summary>
        public byte[] Wrap(ReadOnlySpan<byte> payload)
        {
            var seq = nextSeq++;
            var frame = new byte[payload.Length + 5];
            frame[0] = (byte)FrameKind.Reliable;
            BitConverter.TryWriteBytes(frame.AsSpan(1), seq);
            payload.CopyTo(frame.AsSpan(5));

            unacked.Enqueue((seq, frame));
            bufferedBytes += frame.Length;
            return frame;
        }

        public void OnAck(uint seq)
        {
            while (unacked.Count > 0 && unacked.Peek().Seq <= seq)
            {
                bufferedBytes -= unacked.Dequeue().Frame.Length;
            }
        }

        /// <summary>True when the message is next in line; false for a duplicate. <paramref name="gap"/> means the link lost data.</summary>
        public bool Accept(uint seq, out bool gap)
        {
            gap = seq > LastReceived + 1;
            if (seq != LastReceived + 1)
            {
                return false;
            }

            LastReceived = seq;
            return true;
        }

        public void MarkAckSent() => LastAckSent = LastReceived;

        /// <summary>Everything the other side has not confirmed, in order.</summary>
        public byte[][] Unacknowledged() => unacked.Select(u => u.Frame).ToArray();
    }

    public enum FrameKind : byte
    {
        Unreliable = 0,
        Reliable = 1,
        Ack = 2,
        Hello = 3,
        Welcome = 4,
        Refuse = 5,
        Bye = 6,
        Ping = 7,
        Pong = 8,
    }
}
