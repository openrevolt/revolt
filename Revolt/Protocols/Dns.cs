using System.Buffers.Binary;
using System.Net.Sockets;
using System.Net;
using System.Net.Security;
using System.Text;
using System.Text.Json;
using System.Collections.Frozen;

namespace Revolt.Protocols;

public static class Dns {
    public enum TransportMethod : byte {
        Auto  = 0,
        UDP   = 1,
        TCP   = 2,
        TLS   = 3,
        HTTPS = 4,
        QUIC  = 5,
    }

    public enum RecordType : ushort {
        A     = 1,
        NS    = 2,
        CNAME = 5,
        SOA   = 6,
        PTR   = 12,
        MX    = 15,
        TXT   = 16,
        AAAA  = 28,
        SRV   = 33,
        NSEC  = 47,
        ANY   = 255
    }

    public enum Class : byte {
        IN = 1, //Internet
        CS = 2, //CSNET -Obsolete
        CH = 3, //Chaos -Obsolete
        HS = 4  //Hesiod
    }

    public struct Answer {
        public RecordType type;
        public int ttl;
        public ushort length;
        public byte[] name;
        public string answerString;
        public bool isAuthoritative;
        public bool isAdditional;
        public byte error;
    }

    public static readonly FrozenDictionary<int, string> errorMessages = new Dictionary<int, string>() {
        { 0, "no error" },
        { 1, "query format error" },
        { 2, "server failure" },
        { 3, "no such name" },
        { 4, "function not implemented" },
        { 5, "refused" },
        { 6, "name should not exist" },
        { 7, "RRset should not exist" },
        { 8, "server not authoritative for the zone" },
        { 9, "name not in zone" },
        { 254, "invalid response" }
    }.ToFrozenDictionary();

    public static readonly string[] typeStrings = ["A", "AAAA", "NS", "CNAME", "SOA", "PTR", "MX", "TXT", "SRV", "ANY"];

    public static readonly string[] typeFullNames = [
        "IPv4 Address",
        "IPv6 Address",
        "Name Server",
        "Canonical Name",
        "Start Of Authority",
        "Pointer",
        "Mail Exchange",
        "Text",
        "Service",
        "All types"
    ];

    public static readonly RecordType[] types = [
        RecordType.A,
        RecordType.AAAA,
        RecordType.NS,
        RecordType.CNAME,
        RecordType.SOA,
        RecordType.PTR,
        RecordType.MX,
        RecordType.TXT,
        RecordType.SRV,
        RecordType.ANY
    ];

    public static readonly Ansi.Color[] typesColors = [
        new Ansi.Color(236, 91, 19),
        new Ansi.Color(236, 200, 19),
        new Ansi.Color(164, 236, 19),
        new Ansi.Color(19, 236, 91),
        new Ansi.Color(43, 173, 238),
        new Ansi.Color(81, 109, 251),
        new Ansi.Color(137, 81, 251),
        new Ansi.Color(205, 43, 238),
        new Ansi.Color(236, 19, 164),
        new Ansi.Color(255, 255, 255)
    ];

    public static Answer[] Resolve(string name, string server, RecordType type, int timeout, TransportMethod transport, bool isStandard, bool isInverse, bool showServerStatus, bool isTruncated, bool isRecursive) {
        if (transport == TransportMethod.HTTPS) {
            ResolveOverHttps(name, server, type);
        }
        else if (transport == TransportMethod.QUIC) {
            ResolveOverQuic(name, server, type).GetAwaiter().GetResult();
        }
        
        byte[] query = ConstructQuery([name], type, isStandard, isInverse, showServerStatus, isTruncated, isRecursive);

        byte[] response = transport switch {
            TransportMethod.UDP   => ResolveOverUdp(query, server, timeout),
            TransportMethod.TCP   => ResolveOverTcp(query, server, timeout),
            TransportMethod.TLS   => ResolveOverTls(query, server, timeout),
            TransportMethod.Auto  => query.Length < 4096 ? ResolveOverUdp(query, server, timeout) : ResolveOverTcp(query, server, timeout),
            _                     => query.Length < 4096 ? ResolveOverUdp(query, server, timeout) : ResolveOverTcp(query, server, timeout)
        };

        if (response is null) {
            return [new Answer() {
                error = 2
            }];
        }

        Answer[] answers = ParseAnswers(response, out _, out _, out _);
        return answers;
    }

    private static byte[] ResolveOverUdp(byte[] query, string server, int timeout) {
        if (!IPAddress.TryParse(server, out IPAddress serverIp)) {
            serverIp = NetTools.GetLocalDnsAddress(true);
        }

        try {
            IPEndPoint remoteEndPoint = new IPEndPoint(serverIp, 53);
            using Socket socket = new Socket(SocketType.Dgram, ProtocolType.Udp);

            socket.Connect(remoteEndPoint);
            socket.ReceiveTimeout = timeout;
            socket.Send(query);

            byte[] response = new byte[4096];
            int receivedLength = socket.Receive(response);
            Array.Resize(ref response, receivedLength);

            socket.Close();

            return response;
        }
        catch {
            return null;
        }
    }

    private static byte[] ResolveOverTcp(byte[] query, string server, int timeout) {
        if (!IPAddress.TryParse(server, out IPAddress serverIp)) {
            serverIp = NetTools.GetLocalDnsAddress(true);
        }

        try {
            IPEndPoint remoteEndPoint = new IPEndPoint(serverIp, 53);

            using Socket socket = new Socket(SocketType.Stream, ProtocolType.Tcp);
            socket.Connect(remoteEndPoint);
            socket.ReceiveTimeout = timeout;

            byte[] lengthBytes = BitConverter.GetBytes((short)query.Length);
            if (BitConverter.IsLittleEndian) Array.Reverse(lengthBytes);

            byte[] message = new byte[lengthBytes.Length + query.Length];
            Buffer.BlockCopy(lengthBytes, 0, message, 0, lengthBytes.Length);
            Buffer.BlockCopy(query, 0, message, lengthBytes.Length, query.Length);
            using NetworkStream stream = new NetworkStream(socket);
            stream.Write(message);

            byte[] responseLengthBytes = new byte[2];
            stream.ReadExactly(responseLengthBytes);

            ushort responseLength = BinaryPrimitives.ReadUInt16BigEndian(responseLengthBytes);
            byte[] response = new byte[responseLength];
            stream.ReadExactly(response);

            return response;
        }
        catch {
            return null;
        }
    }

    private static byte[] ResolveOverTls(byte[] query, string server, int timeout) {
        if (!IPAddress.TryParse(server, out IPAddress serverIp)) {
            serverIp = NetTools.GetLocalDnsAddress(true);
        }

        try {
            IPEndPoint remoteEndPoint = new IPEndPoint(serverIp, 853);

            using Socket socket = new Socket(remoteEndPoint.Address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            socket.Connect(remoteEndPoint);

            using Stream stream = new NetworkStream(socket, ownsSocket: true);

            using SslStream secureStream = new SslStream(
                stream,
                false,
                (sender, certificate, chain, errors) => errors == SslPolicyErrors.None,
                null,
                EncryptionPolicy.RequireEncryption
            );

            secureStream.ReadTimeout = timeout;
            secureStream.AuthenticateAsClient(serverIp.ToString());

            secureStream.Write([(byte)(query.Length >> 8), (byte)query.Length]); //length
            secureStream.Flush();

            secureStream.Write(query);
            secureStream.Flush();

            byte[] responseLengthBytes = new byte[2];
            secureStream.ReadExactly(responseLengthBytes, 0, 2);
            ushort responseLength = BinaryPrimitives.ReadUInt16BigEndian(responseLengthBytes);
            byte[] response = new byte[responseLength];
            secureStream.ReadExactly(response, 0, responseLength);

            secureStream.Close();
            socket.Close();

            return response;
        }
        catch {
            return null;

        }
    }

    private static Answer[] ResolveOverHttps(string name, string server, RecordType type) {
        try {
            string url = $"https://{server}/dns-query?name={name}&type={type}";
            using HttpClient client = new HttpClient();
            client.DefaultRequestHeaders.Add("Accept", "application/dns-json");

            HttpResponseMessage responseMessage = client.GetAsync(url).GetAwaiter().GetResult();
            responseMessage.EnsureSuccessStatusCode();

            string data = responseMessage.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            return ParseJsonAnswer(data);
        }
        catch {
            return null;
        }
    }

    private static async Task<Answer[]> ResolveOverQuic(string name, string server, RecordType type) {
        string url = $"https://{server}/dns-query?name={name}&type={type}";

        using HttpClient client = new HttpClient {
            DefaultRequestVersion = HttpVersion.Version30,
            DefaultVersionPolicy = HttpVersionPolicy.RequestVersionExact
        };

        try {
            HttpResponseMessage response = await client.GetAsync(url);
            response.EnsureSuccessStatusCode();

            string body = await response.Content.ReadAsStringAsync();

            return ParseJsonAnswer(body);
        }
        catch {
            return null;
        }
    }

    private static byte[] ConstructQuery(string[] domainNames, RecordType type, bool isStandard, bool isInverse, bool isServerStatus, bool isTruncated, bool isRecursive) {
        ushort questions = (ushort)domainNames.Length;

        int len = 12;
        string[][] labels = new string[domainNames.Length][];

        for (int i = 0; i < labels.Length; i++) {
            labels[i] = domainNames[i].Split('.');

            for (int j = 0; j < labels[i].Length; j++) {
                len += labels[i][j].Length + 1;
            }
            len += 5; //1[null] + 2[type] + 2[class]
        }

        byte[] query = new byte[len];

        //transaction id
        Random rand = new Random();
        query[0] = (byte)rand.Next(0, 255);
        query[1] = (byte)rand.Next(0, 255);

        //DNS query flags
        if (isStandard) query[2] |= 0b10000000;
        if (isInverse) query[2] |= 0b01000000;
        if (isServerStatus) query[2] |= 0b00100000;
        if (isTruncated) query[2] |= 0b00000010;
        if (isRecursive) query[2] |= 0b00000001;

        //questions
        query[4] = (byte)(questions << 8);
        query[5] = (byte)questions;

        //answer RRs
        ushort answers = 0;
        query[6] = (byte)(answers << 8);
        query[7] = (byte)answers;

        //authority RRs
        ushort authority = 0;
        query[8] = (byte)(authority << 8);
        query[9] = (byte)authority;

        //additional RRs
        ushort additional = 0;
        query[10] = (byte)(additional << 8);
        query[11] = (byte)additional;

        short index = 12;

        for (int i = 0; i < labels.Length; i++) {
            for (int j = 0; j < labels[i].Length; j++) {
                query[index++] = (byte)labels[i][j].Length;
                for (int k = 0; k < labels[i][j].Length; k++) {
                    query[index++] = (byte)labels[i][j][k];
                }
            }

            query[index++] = 0x00; //null termination

            query[index++] = 0x00; //type
            query[index++] = (byte)type;

            query[index++] = 0x00; //class
            query[index++] = (byte)Class.IN;
        }

        return query;
    }

    private static Answer[] ParseAnswers(byte[] response, out ushort answerCount, out ushort authorityCount, out ushort additionalCount) {
        answerCount = authorityCount = additionalCount = 0;
        if (response.Length < 12) return [new Answer { error = 254 }];

        int questions = (response[4] << 8) | response[5];
        answerCount = (ushort)((response[6] << 8) | response[7]);
        authorityCount = (ushort)((response[8] << 8) | response[9]);
        additionalCount = (ushort)((response[10] << 8) | response[11]);

        byte error = (byte)(response[3] & 0x0f);
        if (error != 0) return [new Answer { error = error }];

        int cursor = 12;
        int totalRecords = answerCount + authorityCount + additionalCount;
        if (!DnsWireReader.TrySkipQuestions(response, questions, ref cursor)
            || totalRecords > (response.Length - cursor) / 11) {
            return [new Answer { error = 254 }];
        }

        Answer[] result = new Answer[totalRecords];
        for (int i = 0; i < result.Length; i++) {
            if (!DnsWireReader.TryReadRecord(response, ref cursor, out DnsWireReader.Record record)
                || !DnsWireReader.TryFormatData(response, record, out string text)) {
                return [new Answer { error = 254 }];
            }

            result[i] = new Answer {
                type = record.Type,
                ttl = record.Ttl,
                length = (ushort)(record.DataEnd - record.DataStart),
                name = response[record.DataStart..record.DataEnd],
                answerString = text,
                isAuthoritative = i >= answerCount && i < answerCount + authorityCount,
                isAdditional = i >= answerCount + authorityCount
            };
        }
        return result;
    }

    private static Answer[] ParseJsonAnswer(string json) {
        try {
            JsonDocument jsonDocument = JsonDocument.Parse(json);

            JsonElement root = jsonDocument.RootElement;
            if (!root.TryGetProperty("Answer", out JsonElement answersArray)) {
                return [new Answer { error = 1 }];
            }

            List<Answer> answers = [];

            foreach (JsonElement answerElement in answersArray.EnumerateArray()) {
                int ttl = answerElement.TryGetProperty("TTL", out JsonElement ttlElement) ? ttlElement.GetInt32() : 0;
                int type = answerElement.TryGetProperty("type", out JsonElement typeInt) ? typeInt.GetInt32() : 0;
                string answerString = answerElement.TryGetProperty("data", out JsonElement dataElement) ? dataElement.GetString() : string.Empty;

                Answer answer = new Answer {
                    ttl = ttl,
                    type = (RecordType)type,
                    answerString = answerString
                };

                if (!string.IsNullOrEmpty(answer.answerString)) {
                    answer.name = Encoding.UTF8.GetBytes(answer.answerString);
                }

                answers.Add(answer);
            }

            return answers.ToArray();
        }
        catch (JsonException) {
            // Return an error Answer if parsing fails
            return [new Answer { error = 255 }];
        }
    }

}
