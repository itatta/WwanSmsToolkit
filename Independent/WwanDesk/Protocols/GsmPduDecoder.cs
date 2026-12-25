using System.Text;

namespace WwanDesk.Protocols;

public sealed record DecodedSms(string Sender, string Body, DateTimeOffset? SentAt, byte Dcs, byte? ConcatenationReference, byte PartNumber, byte PartCount);

/// <summary>Decoder for GSM SMS-DELIVER PDUs as returned by the Windows MBN SMS store.</summary>
public static class GsmPduDecoder
{
    public static DecodedSms DecodeDeliver(string pduHex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pduHex);
        var data = Convert.FromHexString(new string(pduHex.Where(Uri.IsHexDigit).ToArray()));
        var offset = 0;
        if (data.Length < 2) throw new FormatException("PDU is too short.");
        var smscLength = data[offset++];
        offset = checked(offset + smscLength);
        if (offset + 2 > data.Length) throw new FormatException("SMSC field exceeds PDU length.");

        var first = data[offset++];
        if ((first & 0x03) == 0x01) return DecodeSubmit(data, offset, first);
        if ((first & 0x03) != 0) throw new NotSupportedException("Unsupported SMS TPDU message type.");
        var hasUdh = (first & 0x40) != 0;
        var addressDigits = data[offset++];
        var toa = data[offset++];
        var addressBytes = (addressDigits + 1) / 2;
        Ensure(data, offset, addressBytes + 2 + 7 + 1);
        var sender = DecodeAddress(data.AsSpan(offset, addressBytes), addressDigits, toa);
        offset += addressBytes;
        offset++; // PID
        var dcs = data[offset++];
        var timestamp = DecodeTimestamp(data.AsSpan(offset, 7));
        offset += 7;
        var udl = data[offset++];

        var alphabet = (dcs >> 2) & 0x03;
        var isGsm7 = alphabet == 0;
        var isUcs2 = alphabet == 2;
        if (!isGsm7 && !isUcs2 && alphabet != 1)
            throw new NotSupportedException($"Unsupported SMS data coding scheme 0x{dcs:X2}.");

        var udhBytes = 0;
        byte? concatRef = null;
        byte partNumber = 1, partCount = 1;
        if (hasUdh)
        {
            Ensure(data, offset, 1);
            udhBytes = data[offset] + 1;
            Ensure(data, offset, udhBytes);
            ParseUserDataHeader(data.AsSpan(offset, udhBytes), out concatRef, out partNumber, out partCount);
        }

        string body;
        if (isGsm7)
        {
            var headerSeptets = hasUdh ? (udhBytes * 8 + 6) / 7 : 0;
            var totalBytes = (udl * 7 + 7) / 8;
            Ensure(data, offset, totalBytes);
            var payload = data.AsSpan(offset, totalBytes);
            body = DecodeGsm7(payload, headerSeptets * 7, Math.Max(0, udl - headerSeptets));
        }
        else if (isUcs2)
        {
            Ensure(data, offset, udl);
            var start = hasUdh ? udhBytes : 0;
            if ((udl - start) % 2 != 0) throw new FormatException("UCS-2 user data has an odd byte count.");
            body = Encoding.BigEndianUnicode.GetString(data, offset + start, udl - start);
        }
        else
        {
            Ensure(data, offset, udl);
            var start = hasUdh ? udhBytes : 0;
            body = Encoding.Latin1.GetString(data, offset + start, udl - start);
        }

        return new DecodedSms(sender, body, timestamp, dcs, concatRef, partNumber, partCount);
    }


    /// <summary>Decodes SMS-SUBMIT records, commonly used by the device's sent-message store.</summary>
    private static DecodedSms DecodeSubmit(byte[] data, int offset, byte first)
    {
        var hasUdh = (first & 0x40) != 0;
        Ensure(data, offset, 3);
        offset++; // TP-MR
        var addressDigits = data[offset++];
        var toa = data[offset++];
        var addressBytes = (addressDigits + 1) / 2;
        Ensure(data, offset, addressBytes + 3);
        var recipient = DecodeAddress(data.AsSpan(offset, addressBytes), addressDigits, toa);
        offset += addressBytes;
        offset++; // PID
        var dcs = data[offset++];
        var validityFormat = (first >> 3) & 0x03;
        if (validityFormat == 0x02) { Ensure(data, offset, 1); offset++; } // relative TP-VP
        else if (validityFormat is 0x01 or 0x03) { Ensure(data, offset, 7); offset += 7; }
        Ensure(data, offset, 1);
        var udl = data[offset++];
        var alphabet = (dcs >> 2) & 0x03;
        var isGsm7 = alphabet == 0;
        var isUcs2 = alphabet == 2;
        if (!isGsm7 && !isUcs2 && alphabet != 1)
            throw new NotSupportedException($"Unsupported SMS-SUBMIT data coding scheme 0x{dcs:X2}.");
        var udhBytes = 0;
        byte? concatRef = null;
        byte partNumber = 1, partCount = 1;
        if (hasUdh)
        {
            Ensure(data, offset, 1);
            udhBytes = data[offset] + 1;
            Ensure(data, offset, udhBytes);
            ParseUserDataHeader(data.AsSpan(offset, udhBytes), out concatRef, out partNumber, out partCount);
        }
        string body;
        if (isGsm7)
        {
            var headerSeptets = hasUdh ? (udhBytes * 8 + 6) / 7 : 0;
            var totalBytes = (udl * 7 + 7) / 8;
            Ensure(data, offset, totalBytes);
            body = DecodeGsm7(data.AsSpan(offset, totalBytes), headerSeptets * 7, Math.Max(0, udl - headerSeptets));
        }
        else
        {
            Ensure(data, offset, udl);
            var start = hasUdh ? udhBytes : 0;
            if ((udl - start) % 2 != 0) throw new FormatException("UCS-2 SMS-SUBMIT user data has an odd byte count.");
            body = isUcs2 ? Encoding.BigEndianUnicode.GetString(data, offset + start, udl - start)
                          : Encoding.Latin1.GetString(data, offset + start, udl - start);
        }
        return new DecodedSms(recipient, body, null, dcs, concatRef, partNumber, partCount);
    }

    private static string DecodeAddress(ReadOnlySpan<byte> bytes, int digitCount, byte toa)
    {
        var result = new StringBuilder();
        if ((toa & 0x70) == 0x10) result.Append('+');
        for (var i = 0; i < digitCount; i++)
        {
            var value = (i & 1) == 0 ? bytes[i / 2] & 0x0F : (bytes[i / 2] >> 4) & 0x0F;
            if (value <= 9) result.Append((char)('0' + value));
            else if (value == 0x0A) result.Append('*');
            else if (value == 0x0B) result.Append('#');
            else if (value == 0x0C) result.Append('a');
            else if (value == 0x0D) result.Append('b');
            else if (value == 0x0E) result.Append('c');
            else throw new FormatException("Invalid semi-octet address.");
        }
        return result.ToString();
    }

    private static DateTimeOffset DecodeTimestamp(ReadOnlySpan<byte> value)
    {
        var year = DecodeBcd(value[0]); year += year >= 70 ? 1900 : 2000;
        var month = DecodeBcd(value[1]);
        var day = DecodeBcd(value[2]);
        var hour = DecodeBcd(value[3]);
        var minute = DecodeBcd(value[4]);
        var second = DecodeBcd(value[5]);
        var tz = value[6];
        var negative = (tz & 0x08) != 0;
        var quarters = DecodeBcd((byte)(tz & 0xF7));
        var offset = TimeSpan.FromMinutes(quarters * 15 * (negative ? -1 : 1));
        return new DateTimeOffset(year, month, day, hour, minute, second, offset);
    }

    private static int DecodeBcd(byte value) => ((value & 0x0F) * 10) + ((value >> 4) & 0x0F);

    private static void ParseUserDataHeader(ReadOnlySpan<byte> header, out byte? reference, out byte part, out byte total)
    {
        reference = null; part = 1; total = 1;
        var index = 1;
        while (index + 1 < header.Length)
        {
            var id = header[index++];
            var length = header[index++];
            if (index + length > header.Length) throw new FormatException("Malformed SMS user data header.");
            if (id == 0x00 && length == 3)
            {
                reference = header[index]; total = header[index + 1]; part = header[index + 2];
            }
            else if (id == 0x08 && length == 4)
            {
                reference = header[index + 1]; total = header[index + 2]; part = header[index + 3];
            }
            index += length;
        }
    }

    private static string DecodeGsm7(ReadOnlySpan<byte> packed, int startBit, int septetCount)
    {
        var output = new StringBuilder(septetCount);
        var escaped = false;
        for (var i = 0; i < septetCount; i++)
        {
            var bit = startBit + i * 7;
            var index = bit / 8;
            var shift = bit % 8;
            var value = (packed[index] >> shift) & 0x7F;
            if (shift > 1 && index + 1 < packed.Length) value |= (packed[index + 1] << (8 - shift)) & 0x7F;
            if (escaped) { output.Append(DecodeExtension((byte)value)); escaped = false; }
            else if (value == 0x1B) escaped = true;
            else output.Append(DecodeBasic((byte)value));
        }
        if (escaped) output.Append('�');
        return output.ToString();
    }

    private static char DecodeBasic(byte value)
    {
        const string table = "@£$¥èéùìòÇ\nØø\rÅåΔ_ΦΓΛΩΠΨΣΘΞ\u001BÆæßÉ !\"#¤%&'()*+,-./0123456789:;<=>?¡ABCDEFGHIJKLMNOPQRSTUVWXYZÄÖÑÜ§¿abcdefghijklmnopqrstuvwxyzäöñüà";
        return value < table.Length ? table[value] : '�';
    }

    private static char DecodeExtension(byte value) => value switch
    {
        0x0A => '\f', 0x14 => '^', 0x28 => '{', 0x29 => '}', 0x2F => '\\',
        0x3C => '[', 0x3D => '~', 0x3E => ']', 0x40 => '|', 0x65 => '€', _ => '�'
    };

    private static void Ensure(byte[] data, int offset, int count)
    {
        if (offset < 0 || count < 0 || offset > data.Length - count)
            throw new FormatException("PDU field exceeds message length.");
    }
}
