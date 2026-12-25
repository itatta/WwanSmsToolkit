using WwanDesk.Protocols;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static IReadOnlyList<EncodedSmsPart> Encode(string body) =>
    GsmPduEncoder.EncodeSubmit("+8613800138000", body);

var gsm160 = Encode(new string('A', 160));
Require(gsm160.Count == 1, "160 GSM-7 septets must fit in one SMS.");
Require(gsm160[0].UsesGsm7, "ASCII text should use GSM-7.");
var gsm161 = Encode(new string('A', 161));
Require(gsm161.Count == 2 && gsm161[0].PartCount == 2, "161 GSM-7 septets must split into two parts.");

var extension80 = Encode(new string('^', 80));
Require(extension80.Count == 1, "80 GSM extension characters (160 septets) must fit in one SMS.");
var extension81 = Encode(new string('^', 81));
Require(extension81.Count == 2, "81 GSM extension characters (162 septets) must split.");

var chinese70 = Encode(new string('中', 70));
Require(chinese70.Count == 1 && !chinese70[0].UsesGsm7, "70 UCS-2 code units must fit in one SMS.");
var chinese71 = Encode(new string('中', 71));
Require(chinese71.Count == 2, "71 UCS-2 code units must split into two parts.");

foreach (var part in gsm161.Concat(chinese71))
{
    var bytes = Convert.FromHexString(part.PduHex);
    Require(bytes.Length == part.TpduLength, "MBN PDU size must equal TPDU byte length.");
    Require((bytes[0] & 0x40) != 0, "Multipart SMS must set the UDHI bit.");
}

var delivered = GsmPduDecoder.DecodeDeliver("00000D91683108108300F000006221523100000005C8329BFD06");
Require(delivered.Sender == "+8613800138000", "SMS-DELIVER sender address must decode correctly.");
Require(delivered.Body == "Hello", "GSM-7 packed text must decode correctly.");
Require(delivered.SentAt is { Year: 2026, Month: 12 }, "SMS service-center timestamp must decode correctly.");


var submitted = GsmPduEncoder.EncodeSubmit("+8613800138000", "sent test").Single();
var decodedSubmit = GsmPduDecoder.DecodeDeliver("00" + submitted.PduHex);
Require(decodedSubmit.Sender == "+8613800138000", "SMS-SUBMIT recipient must decode correctly.");
Require(decodedSubmit.Body == "sent test", "SMS-SUBMIT text must decode correctly.");
Require(decodedSubmit.SentAt is null, "SMS-SUBMIT has no service-center timestamp.");
\nvar assembler = new SmsPartAssembler();
var partTime = DateTimeOffset.UtcNow;
var part2 = new DecodedSms("+8613800138000", "乙", partTime, 0x08, 0x31, 2, 2);
var part1 = new DecodedSms("+8613800138000", "甲", partTime, 0x08, 0x31, 1, 2);
Require(assembler.Add(part2) is null, "Incomplete multipart SMS must not be emitted.");
Require(assembler.Add(part1) == "甲乙", "Multipart SMS must be reassembled in sequence order.");

var indexedAssembler = new SmsPartAssembler();
Require(indexedAssembler.AddWithMetadata(part2, 22) is null, "Indexed multipart message should remain pending.");
var indexedResult = indexedAssembler.AddWithMetadata(part1, 11);
if (indexedResult is null) throw new InvalidOperationException("Indexed multipart message was not completed.");
Require(indexedResult.Body == "甲乙", "Indexed multipart message body must be reassembled.");
Require(indexedResult.DeviceIndexes.SequenceEqual(new uint[] { 11, 22 }), "All physical SMS indexes must be retained for deletion.");

var rejected = false;
try { GsmPduEncoder.EncodeSubmit("abc123", "test"); }
catch (ArgumentException) { rejected = true; }
Require(rejected, "Invalid recipient characters must be rejected.");

Console.WriteLine("WwanDesk protocol self-tests passed.");
