using System.Text;

namespace WwanDesk.Protocols;

public sealed record EncodedSmsPart(string PduHex, byte TpduLength, int PartNumber, int PartCount, bool UsesGsm7);

/// <summary>3GPP SMS-SUBMIT encoder. It creates TPDU data without the SMSC prefix, as required by IMbnSms.SmsSendPdu.</summary>
public static class GsmPduEncoder
{
    private static int _reference;
    private static readonly Dictionary<char, byte> Basic = BuildBasic();
    private static readonly Dictionary<char, byte> Extension = new()
    {
        ['\f']=0x0A, ['^']=0x14, ['{']=0x28, ['}']=0x29, ['\\']=0x2F,
        ['[']=0x3C, ['~']=0x3D, [']']=0x3E, ['|']=0x40, ['€']=0x65
    };

    public static IReadOnlyList<EncodedSmsPart> EncodeSubmit(string recipient, string text)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recipient);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var normalized = NormalizeNumber(recipient);
        var gsm = TryEncodeSeptets(text, out var septets);
        var unicodeUnits = text.EnumerateRunes().Sum(r => r.Utf16SequenceLength);
        var chunks = gsm
            ? (septets.Count <= 160 ? new List<string> { text } : SplitSeptets(text, 153, 160))
            : (unicodeUnits <= 70 ? new List<string> { text } : SplitUnicode(text, 67, 70));
        var multipart = chunks.Count > 1;
        var reference = (byte)(Interlocked.Increment(ref _reference) & 0xFF);
        var result = new List<EncodedSmsPart>(chunks.Count);

        for (var i = 0; i < chunks.Count; i++)
        {
            var userData = gsm
                ? PackGsm7(TryEncodeSeptets(chunks[i], out var partSeptets) ? partSeptets : throw new InvalidOperationException("GSM-7 split produced an invalid segment."), multipart, reference, (byte)(i + 1), (byte)chunks.Count)
                : PackUcs2(chunks[i], multipart, reference, (byte)(i + 1), (byte)chunks.Count);
            var address = EncodeAddress(normalized);
            var firstOctet = (byte)(multipart ? 0x51 : 0x11);
            var dcs = (byte)(gsm ? 0x00 : 0x08);
            var validity = (byte)0xA7;
            var udl = gsm
                ? (byte)((multipart ? 7 : 0) + partSeptetCount(chunks[i]))
                : checked((byte)userData.Length);
            var tpdu = new List<byte> { firstOctet, 0x00, address.DigitCount, address.TypeOfAddress };
            tpdu.AddRange(address.Bytes);
            tpdu.Add(0x00); tpdu.Add(dcs); tpdu.Add(validity); tpdu.Add(udl); tpdu.AddRange(userData);
            var bytes = tpdu.ToArray();
            result.Add(new EncodedSmsPart(Convert.ToHexString(bytes), checked((byte)bytes.Length), i + 1, chunks.Count, gsm));
        }
        return result;
    }

    private static int partSeptetCount(string text)
    {
        TryEncodeSeptets(text, out var value);
        return value.Count;
    }

    private static byte[] PackGsm7(IReadOnlyList<byte> septets, bool multipart, byte reference, byte part, byte total)
    {
        var header = multipart ? new byte[] { 0x05, 0x00, 0x03, reference, total, part } : Array.Empty<byte>();
        var headerBits = header.Length * 8;
        var textOffset = multipart ? ((headerBits + 6) / 7) * 7 : 0;
        var totalBits = textOffset + septets.Count * 7;
        var output = new byte[(totalBits + 7) / 8];
        header.CopyTo(output, 0);
        for (var i = 0; i < septets.Count; i++)
        {
            var value = septets[i];
            var bit = textOffset + i * 7;
            for (var b = 0; b < 7; b++)
                if ((value & (1 << b)) != 0)
                    output[(bit + b) / 8] |= (byte)(1 << ((bit + b) % 8));
        }
        return output;
    }

    private static byte[] PackUcs2(string text, bool multipart, byte reference, byte part, byte total)
    {
        var body = Encoding.BigEndianUnicode.GetBytes(text);
        if (!multipart) return body;
        var output = new byte[6 + body.Length];
        new byte[] { 0x05, 0x00, 0x03, reference, total, part }.CopyTo(output, 0);
        body.CopyTo(output, 6);
        return output;
    }

    private static bool TryEncodeSeptets(string text, out List<byte> septets)
    {
        septets = new List<byte>();
        foreach (var rune in text.EnumerateRunes())
        {
            if (!rune.IsBmp || !char.TryParse(rune.ToString(), out var c)) return false;
            if (Basic.TryGetValue(c, out var value)) septets.Add(value);
            else if (Extension.TryGetValue(c, out value)) { septets.Add(0x1B); septets.Add(value); }
            else return false;
        }
        return true;
    }

    private static List<string> SplitSeptets(string text, int multiLimit, int singleLimit)
    {
        var chunks = new List<string>();
        var current = new StringBuilder();
        var count = 0;
        foreach (var c in text)
        {
            var cost = Extension.ContainsKey(c) ? 2 : 1;
            if (count + cost > singleLimit) throw new ArgumentException("SMS text exceeds the supported GSM-7 payload.");
            if (count + cost > multiLimit && current.Length > 0)
            {
                chunks.Add(current.ToString()); current.Clear(); count = 0;
            }
            current.Append(c); count += cost;
        }
        if (current.Length > 0) chunks.Add(current.ToString());
        return chunks;
    }

    private static List<string> SplitUnicode(string text, int multiLimit, int singleLimit)
    {
        var chunks = new List<string>();
        var current = new StringBuilder();
        var units = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            var cost = rune.Utf16SequenceLength;
            if (units + cost > singleLimit) throw new ArgumentException("SMS text exceeds the supported UCS-2 payload.");
            if (units + cost > multiLimit && current.Length > 0)
            {
                chunks.Add(current.ToString()); current.Clear(); units = 0;
            }
            current.Append(rune.ToString()); units += cost;
        }
        if (current.Length > 0) chunks.Add(current.ToString());
        return chunks;
    }

    private static (byte DigitCount, byte TypeOfAddress, byte[] Bytes) EncodeAddress(string number)
    {
        var international = number.StartsWith('+');
        var digits = international ? number[1..] : number;
        var output = new List<byte>();
        for (var i = 0; i < digits.Length; i += 2)
        {
            var low = (byte)(digits[i] - '0');
            var high = i + 1 < digits.Length ? (byte)(digits[i + 1] - '0') : (byte)0x0F;
            output.Add((byte)(low | (high << 4)));
        }
        return (checked((byte)digits.Length), international ? (byte)0x91 : (byte)0x81, output.ToArray());
    }

    private static string NormalizeNumber(string number)
    {
        if (number.Any(c => !char.IsAsciiDigit(c) && c is not '+' and not ' ' and not '-' and not '(' and not ')'))
            throw new ArgumentException("Recipient contains unsupported characters.", nameof(number));
        var normalized = new string(number.Where(c => char.IsAsciiDigit(c) || c == '+').ToArray());
        if (normalized.StartsWith("++", StringComparison.Ordinal) || normalized.Count(c => c == '+') > 1 ||
            (normalized.Contains('+') && !normalized.StartsWith('+')) ||
            normalized.TrimStart('+').Length is < 3 or > 20)
            throw new ArgumentException("Recipient must be a valid international or national phone number.", nameof(number));
        return normalized;
    }

    private static Dictionary<char, byte> BuildBasic()
    {
        const string chars = "@£$¥èéùìòÇ\nØø\rÅåΔ_ΦΓΛΩΠΨΣΘΞ\u001BÆæßÉ !\"#¤%&'()*+,-./0123456789:;<=>?¡ABCDEFGHIJKLMNOPQRSTUVWXYZÄÖÑÜ§¿abcdefghijklmnopqrstuvwxyzäöñüà";
        var map = new Dictionary<char, byte>();
        for (var i = 0; i < chars.Length; i++) map[chars[i]] = (byte)i;
        return map;
    }
}
