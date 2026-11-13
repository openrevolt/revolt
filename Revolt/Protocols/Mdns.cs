using System.Net;
using System.Net.Sockets;
using System.Text;

using static Revolt.Protocols.Dns;

namespace Revolt.Protocols;

public static class Mdns {
    private const int timeout = 1000;
    private const int port    = 5353;
    private static readonly IPAddress multicastAddressV4 = IPAddress.Parse("224.0.0.251");
    private static readonly IPAddress multicastAddressV6 = IPAddress.Parse("ff02::fb");

    public const string anyDeviceQuery = "_services._dns-sd._udp.local";

    public struct Answer {
        public RecordType type;
        public int        ttl;
        public ushort     length;
        public string     questionString;
        public string     answerString;
        public IPAddress  remote;
        public bool       isAuthoritative;
        public bool       isAdditional;
        public byte       error;
    }

    public static List<Answer> Resolve(string queryString, int timeout = timeout, RecordType type = RecordType.A, bool includeAdditionalRrs = false) {
        byte[] request = ConstructQuery(queryString, type);

        List<byte[]> receivedData = [];
        List<IPAddress> senders = [];

        IPAddress[] ipAddresses = NetTools.GetDirectIpAddresses();
        for (int i = 0; i < ipAddresses.Length && receivedData.Count == 0; i++) {
            if (IPAddress.IsLoopback(ipAddresses[i])) continue;

            using Socket socket = CreateAndBindSocket(ipAddresses[i], timeout, out IPEndPoint remoteEndPoint);
            if (socket == null) continue;

            try {
                socket.SendTo(request, remoteEndPoint);

                DateTime endTime = DateTime.Now.AddMilliseconds(timeout);
                while (DateTime.Now <= endTime) {
                    byte[] reply = new byte[1024];

                    try {
                        EndPoint remoteEP = new IPEndPoint(IPAddress.Any, 0);
                        int length = socket.ReceiveFrom(reply, ref remoteEP);

                        if (length > 0) {
                            byte[] actualReply = new byte[length];
                            Array.Copy(reply, actualReply, length);

                            receivedData.Add(actualReply);
                            senders.Add(((IPEndPoint)remoteEP).Address);
                        }
                    }
                    catch { }
                }
            }
            catch { }
        }

        List<Answer> answers = [];

        for (int i = 0; i < receivedData.Count; i++) {
            byte[] response = receivedData[i];

            try {
                Answer[] answer = ParseAnswers(response, senders[i], out _, out _, out _, includeAdditionalRrs);

                foreach (Answer ans in answer) {
                    if (answers.FindIndex(o => o.remote == ans.remote) > -1) continue;
                    answers.Add(ans);
                }
            }
            catch { }
        }

        return answers;
    }

    private static byte[] ConstructQuery(string queryString, RecordType type) {
        int len = 12;
        string[] label = queryString.Split('.');

        for (int i = 0; i < label.Length; i++) {
            len += label[i].Length + 1;
        }
        len += 5; //1[null] + 2[type] + 2[class]

        byte[] query = new byte[len];

        //transaction id
        Random rand = new Random();
        query[0] = (byte)rand.Next(0, 255);
        query[1] = (byte)rand.Next(0, 255);

        //flags
        query[2] = 0x00;
        query[3] = 0x00;

        //questions
        query[4] = 0x00;
        query[5] = 0x01;

        //answer RRs
        query[6] = 0x00;
        query[7] = 0x00;

        //authority RRs
        query[8] = 0x00;
        query[9] = 0x00;

        //additional RRs
        query[10] = 0x00;
        query[11] = 0x00;

        //question
        short index = 12;
        for (int i = 0; i < label.Length; i++) {
            query[index++] = (byte)label[i].Length;
            for (int j = 0; j < label[i].Length; j++) {
                query[index++] = (byte)label[i][j];
            }
        }

        query[index++] = 0x00; //null termination

        query[index++] = 0x00; //type
        query[index++] = (byte)type;

        query[index++] = 0x00; //class
        query[index++] = (byte)Dns.Class.IN;

        return query;
    }

    private static Socket CreateAndBindSocket(IPAddress localAddress, int timeout, out IPEndPoint remoteEndPoint) {
        Socket socket = null;
        remoteEndPoint = null;

        try {
            if (localAddress.AddressFamily == AddressFamily.InterNetwork) {
                socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
                socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.AddMembership, new MulticastOption(multicastAddressV4, localAddress));
                remoteEndPoint = new IPEndPoint(multicastAddressV4, port);
            }
            else if (localAddress.AddressFamily == AddressFamily.InterNetworkV6) {
                socket = new Socket(AddressFamily.InterNetworkV6, SocketType.Dgram, ProtocolType.Udp);
                socket.SetSocketOption(SocketOptionLevel.IPv6, SocketOptionName.AddMembership, new IPv6MulticastOption(multicastAddressV6));
                remoteEndPoint = new IPEndPoint(multicastAddressV6, port);
            }
            else {
                return null;
            }

            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            socket.Bind(new IPEndPoint(localAddress, port));
            socket.ReceiveTimeout = timeout;

            return socket;
        }
        catch {
            socket?.Dispose();
            return null;
        }
    }

    private static Answer[] ParseAnswers(byte[] response, IPAddress remoteEndPoint, out ushort answerCount, out ushort authorityCount, out ushort additionalCount, bool additionalString) {
        answerCount = authorityCount = additionalCount = 0;
        if (response.Length < 12 || (response[3] & 0x0f) != 0) return [];

        int questions = (response[4] << 8) | response[5];
        answerCount = (ushort)((response[6] << 8) | response[7]);
        authorityCount = (ushort)((response[8] << 8) | response[9]);
        additionalCount = (ushort)((response[10] << 8) | response[11]);

        int cursor = 12;
        int totalRecords = answerCount + authorityCount + additionalCount;
        if (!DnsWireReader.TrySkipQuestions(response, questions, ref cursor)
            || totalRecords > (response.Length - cursor) / 11) {
            return [];
        }

        int includedRecords = additionalString ? totalRecords : answerCount;
        Answer[] result = new Answer[includedRecords];
        for (int i = 0; i < totalRecords; i++) {
            if (!DnsWireReader.TryReadRecord(response, ref cursor, out DnsWireReader.Record record)
                || !DnsWireReader.TryFormatData(response, record, out string text)) {
                return [];
            }

            if (i >= includedRecords) continue;
            result[i] = new Answer {
                questionString = record.Owner,
                answerString = text ?? Convert.ToHexString(response.AsSpan(record.DataStart, record.DataEnd - record.DataStart)),
                remote = remoteEndPoint,
                type = record.Type,
                ttl = record.Ttl,
                length = (ushort)(record.DataEnd - record.DataStart),
                isAuthoritative = i >= answerCount && i < answerCount + authorityCount,
                isAdditional = i >= answerCount + authorityCount
            };
        }
        return result;
    }

    private static byte[] Serialize(byte[] request, List<byte[]> data, List<Answer> answers) {
        StringBuilder builder = new StringBuilder();

        builder.Append('{');

        if (answers.Count > 0 && answers[0].error > 0) {
            string errorMessage = answers[0].error switch {
                0   => "no error",
                1   => "query format error",
                2   => "server failure",
                3   => "no such name",
                4   => "function not implemented",
                5   => "refused",
                6   => "name should not exist",
                7   => "RRset should not exist",
                8   => "server not authoritative for the zone",
                9   => "name not in zone",
                254 => "invalid response",
                _   => "unknown error"
            };
            builder.Append($"\"error\":\"{errorMessage}\",\"errorcode\": \"{answers[0].error}\",");
        }

        builder.Append("\"req\":[");
        for (int i = 0; i < request.Length; i++) {
            if (i > 0) builder.Append(',');
            builder.Append(request[i]);
        }
        builder.Append("],");

        builder.Append("\"res\":[");
        bool first = true;
        for (int i = 0; i < data.Count; i++) {
            if (!first) builder.Append(',');

            builder.Append('[');
            for (int j = 0; j < data[i].Length; j++) {
                if (j > 0) builder.Append(',');
                builder.Append(data[i][j]);
            }
            builder.Append(']');
            first = false;
        }
        builder.Append("],");

        builder.Append("\"answer\":[");
        int count = 0;
        for (int i = 0; i < answers.Count; i++) {
            //if (answers[i].isAuthoritative || answers[i].isAdditional) continue;

            string name = answers[i].answerString;
            if (name is null) continue;

            if (answers[i].type == RecordType.TXT) {
                int delimiter = name.IndexOf((char)65533);
                if (delimiter > -1) {
                    name = name[..delimiter];
                }
                name = name.Trim();
            }

            for (byte j = 0; j < 32; j++) {
                name = name.Replace(((char)j).ToString(), "");
            }
            for (byte j = 127; j < 255; j++) {
                name = name.Replace(((char)j).ToString(), "");
            }

            if (name.Length == 0) continue;
            if (name.Length == 1 && name[0] == 0) continue;

            if (count > 0) builder.Append(',');

            builder.Append('{');

            builder.Append(answers[i].type switch
            {
                RecordType.A => "\"type\":\"A\",",
                RecordType.NS => "\"type\":\"NS\",",
                RecordType.CNAME => "\"type\":\"CNAME\",",
                RecordType.SOA => "\"type\":\"SOA\",",
                RecordType.PTR => "\"type\":\"PTR\",",
                RecordType.MX => "\"type\":\"MX\",",
                RecordType.TXT => "\"type\":\"TXT\",",
                RecordType.AAAA => "\"type\":\"AAAA\",",
                RecordType.NSEC => "\"type\":\"NSEC\",",
                RecordType.SRV => "\"type\":\"SRV\",",
                _ => "\"type\":\"unknown\",",
            });

            builder.Append($"\"name\":\"{name}\",");

            builder.Append($"\"ttl\":\"{answers[i].ttl}\",");
            builder.Append($"\"remote\":\"{answers[i].remote.ToString()}\"");

            builder.Append('}');

            count++;
        }
        builder.Append(']');

        builder.Append('}');

        return Encoding.UTF8.GetBytes(builder.ToString());
    }
}