using System.Buffers.Binary;
using System.Text;

using static Revolt.Protocols.Dns;

namespace Revolt.Protocols;

internal static class DnsWireReader {
    internal readonly record struct Record(string Owner, RecordType Type, int Ttl, int DataStart, int DataEnd);

    internal static bool TrySkipQuestions(ReadOnlySpan<byte> message, int count, ref int cursor) {
        for (int i = 0; i < count; i++) {
            if (!TryReadName(message, ref cursor, message.Length, out _) || message.Length - cursor < 4) {
                return false;
            }
            cursor += 4; // QTYPE and QCLASS
        }
        return true;
    }

    internal static bool TryReadRecord(ReadOnlySpan<byte> message, ref int cursor, out Record record) {
        record = default;
        if (!TryReadName(message, ref cursor, message.Length, out string owner) || message.Length - cursor < 10) {
            return false;
        }

        ushort type = BinaryPrimitives.ReadUInt16BigEndian(message[cursor..]);
        int ttl = BinaryPrimitives.ReadInt32BigEndian(message[(cursor + 4)..]);
        int length = BinaryPrimitives.ReadUInt16BigEndian(message[(cursor + 8)..]);
        int start = cursor + 10;
        if (length > message.Length - start) return false;

        cursor = start + length;
        record = new Record(owner, (RecordType)type, ttl, start, cursor);
        return true;
    }

    internal static bool TryReadName(ReadOnlySpan<byte> message, ref int cursor, int end, out string name) {
        name = null;
        Span<char> text = stackalloc char[253];
        int length = 0;
        int index = cursor;
        int pointerLimit = cursor;
        bool compressed = false;

        while (index < end) {
            int labelLength = message[index++];
            if (labelLength == 0) {
                if (!compressed) cursor = index;
                name = length == 0 ? "." : new string(text[..length]);
                return true;
            }

            if ((labelLength & 0xc0) == 0xc0) {
                if (index >= end) return false;

                int target = ((labelLength & 0x3f) << 8) | message[index++];
                // Every jump must target an earlier name. Bound expansion before
                // the current name to prevent reading its labels again.
                if (target < 12 || target >= pointerLimit) return false;
                if (!compressed) cursor = index;
                compressed = true;
                end = pointerLimit;
                pointerLimit = target;
                index = target;
                continue;
            }

            int separator = length == 0 ? 0 : 1;
            if (labelLength > 63 || labelLength > end - index || separator + labelLength > text.Length - length) {
                return false;
            }

            if (separator != 0) text[length++] = '.';
            foreach (byte character in message.Slice(index, labelLength)) {
                text[length++] = (char)character;
            }
            index += labelLength;
        }

        return false;
    }

    internal static bool TryFormatData(ReadOnlySpan<byte> message, Record record, out string text) {
        text = null;
        int start = record.DataStart;
        int end = record.DataEnd;
        ReadOnlySpan<byte> data = message[start..end];

        switch (record.Type) {
        case RecordType.A:
            if (data.Length != 4) return false;
            text = $"{data[0]}.{data[1]}.{data[2]}.{data[3]}";
            return true;
        case RecordType.AAAA:
            if (data.Length != 16) return false;
            string[] groups = new string[8];
            for (int i = 0; i < groups.Length; i++) {
                groups[i] = BinaryPrimitives.ReadUInt16BigEndian(data[(i * 2)..]).ToString("x4");
            }
            text = string.Join(":", groups);
            return true;
        case RecordType.NS:
        case RecordType.CNAME:
        case RecordType.PTR:
            return TryReadName(message, ref start, end, out text) && start == end;
        case RecordType.MX:
            if (data.Length < 3) return false;
            start += 2; // preference
            return TryReadName(message, ref start, end, out text) && start == end;
        case RecordType.SRV:
            if (data.Length < 7) return false;
            ushort port = BinaryPrimitives.ReadUInt16BigEndian(data[4..]);
            start += 6; // priority, weight and port
            if (!TryReadName(message, ref start, end, out string target) || start != end) return false;
            text = $"{target}:{port}";
            return true;
        case RecordType.SOA:
            return TryReadName(message, ref start, end, out text)
                && TryReadName(message, ref start, end, out _)
                && end - start == 20; // five 32-bit fields
        case RecordType.NSEC:
            return TryReadName(message, ref start, end, out text);
        case RecordType.TXT:
            if (data.IsEmpty) return false;
            StringBuilder builder = new StringBuilder();
            while (!data.IsEmpty) {
                int length = data[0];
                data = data[1..];
                if (length > data.Length) return false;
                if (builder.Length > 0) builder.Append(' ');
                builder.Append(Encoding.UTF8.GetString(data[..length]));
                data = data[length..];
            }
            text = builder.ToString();
            return true;
        default:
            return true;
        }
    }
}
