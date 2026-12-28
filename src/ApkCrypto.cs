using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ApkForge
{
    /// <summary>
    /// Pure .NET 4.x (C# 5) RSA-2048 keypair + PKCS#8 + X.509 v3 DER +
    /// PKCS#7 v1 JAR signing + APK Signature Scheme v2 (0x7109871a).
    /// Fully compatible with Android ApkForge.apk keystore.json format!
    /// </summary>
    public static class ApkCrypto
    {
        private const int CHUNK_SIZE = 1024 * 1024;
        private const int SIG_ALG_RSA_SHA256 = 0x0103;
        private const int APK_SIG_V2_BLOCK_ID = 0x7109871a;

        public sealed class SigningIdentity
        {
            public RSAParameters RsaParams;
            public byte[] PrivateKeyPkcs8;
            public byte[] PublicKeyX509;
            public byte[] CertDer;
            public byte[] SerialBytes; // unsigned big-endian
            public string Sha256Fingerprint;

            public KeystoreData ToKeystoreData()
            {
                return new KeystoreData
                {
                    privateKeyPkcs8 = Convert.ToBase64String(PrivateKeyPkcs8),
                    publicKeyX509 = Convert.ToBase64String(PublicKeyX509),
                    certDer = Convert.ToBase64String(CertDer),
                    serialHex = BytesToHexUpper(SerialBytes, false),
                    sha256Fingerprint = Sha256Fingerprint
                };
            }
        }

        public static SigningIdentity GenerateIdentity(string commonName)
        {
            using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider(2048))
            {
                rsa.PersistKeyInCsp = false;
                RSAParameters p = rsa.ExportParameters(true);

                byte[] serial = new byte[8];
                using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) rng.GetBytes(serial);
                serial[0] = (byte)((serial[0] & 0x7F) | 0x01);

                byte[] pubSpki = EncodeSubjectPublicKeyInfo(p);
                byte[] privPkcs8 = EncodePkcs8PrivateKey(p);
                byte[] certDer = BuildSelfSignedX509(p, pubSpki, serial, commonName);

                return new SigningIdentity
                {
                    RsaParams = p,
                    PrivateKeyPkcs8 = privPkcs8,
                    PublicKeyX509 = pubSpki,
                    CertDer = certDer,
                    SerialBytes = serial,
                    Sha256Fingerprint = ComputeFingerprint(certDer)
                };
            }
        }

        public static SigningIdentity FromKeystoreData(KeystoreData kd)
        {
            byte[] privPkcs8 = Convert.FromBase64String(kd.privateKeyPkcs8);
            byte[] pubX509 = Convert.FromBase64String(kd.publicKeyX509);
            byte[] certDer = Convert.FromBase64String(kd.certDer);
            byte[] serial = HexToBytes(kd.serialHex);
            RSAParameters p = DecodePkcs8PrivateKey(privPkcs8);
            return new SigningIdentity
            {
                RsaParams = p,
                PrivateKeyPkcs8 = privPkcs8,
                PublicKeyX509 = pubX509,
                CertDer = certDer,
                SerialBytes = serial,
                Sha256Fingerprint = ComputeFingerprint(certDer)
            };
        }

        public static string ComputeFingerprint(byte[] certDer)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return BytesToHexUpper(sha.ComputeHash(certDer), true);
            }
        }

        private static byte[] SignRsaSha256(RSAParameters p, byte[] data)
        {
            // Use CspParameters ProviderType=24 (PROV_RSA_AES) so SHA-256 signing always succeeds on .NET 4.x
            CspParameters csp = new CspParameters(24);
            using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider(csp))
            {
                rsa.PersistKeyInCsp = false;
                rsa.ImportParameters(p);
                return rsa.SignData(data, CryptoConfig.MapNameToOID("SHA256"));
            }
        }

        // --- v1 JAR Signature (MANIFEST.MF, APKFORGE.SF, APKFORGE.RSA) ---

        public static Dictionary<string, byte[]> BuildV1MetaInf(List<KeyValuePair<string, byte[]>> entries, SigningIdentity id)
        {
            StringBuilder mf = new StringBuilder();
            mf.Append("Manifest-Version: 1.0\r\n");
            mf.Append("Created-By: ApkForge\r\n\r\n");

            List<KeyValuePair<string, string>> sections = new List<KeyValuePair<string, string>>();
            using (SHA256 sha = SHA256.Create())
            {
                for (int i = 0; i < entries.Count; i++)
                {
                    string name = entries[i].Key;
                    if (name.StartsWith("META-INF/", StringComparison.Ordinal)) continue;
                    string dig = Convert.ToBase64String(sha.ComputeHash(entries[i].Value));
                    StringBuilder sec = new StringBuilder();
                    AppendManifestLine(sec, "Name: " + name);
                    AppendManifestLine(sec, "SHA-256-Digest: " + dig);
                    sec.Append("\r\n");
                    string secStr = sec.ToString();
                    mf.Append(secStr);
                    sections.Add(new KeyValuePair<string, string>(name, secStr));
                }

                byte[] mfBytes = Encoding.UTF8.GetBytes(mf.ToString());
                string mfDig = Convert.ToBase64String(sha.ComputeHash(mfBytes));

                StringBuilder sf = new StringBuilder();
                sf.Append("Signature-Version: 1.0\r\n");
                sf.Append("Created-By: ApkForge\r\n");
                sf.Append("SHA-256-Digest-Manifest: ").Append(mfDig).Append("\r\n");
                sf.Append("X-Android-APK-Signed: 2\r\n\r\n");

                for (int i = 0; i < sections.Count; i++)
                {
                    string sDig = Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(sections[i].Value)));
                    AppendManifestLine(sf, "Name: " + sections[i].Key);
                    AppendManifestLine(sf, "SHA-256-Digest: " + sDig);
                    sf.Append("\r\n");
                }

                byte[] sfBytes = Encoding.UTF8.GetBytes(sf.ToString());
                byte[] rsaBlock = BuildPkcs7SignedData(sfBytes, id);

                Dictionary<string, byte[]> result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                result["META-INF/MANIFEST.MF"] = mfBytes;
                result["META-INF/APKFORGE.SF"] = sfBytes;
                result["META-INF/APKFORGE.RSA"] = rsaBlock;
                return result;
            }
        }

        private static void AppendManifestLine(StringBuilder sb, string line)
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(line);
            if (utf8.Length <= 70)
            {
                sb.Append(line).Append("\r\n");
                return;
            }
            int offset = 0;
            bool first = true;
            while (offset < utf8.Length)
            {
                int max = first ? 70 : 69;
                int len = Math.Min(max, utf8.Length - offset);
                while (offset + len < utf8.Length && (utf8[offset + len] & 0xC0) == 0x80) len--;
                if (!first) sb.Append(' ');
                sb.Append(Encoding.UTF8.GetString(utf8, offset, len)).Append("\r\n");
                offset += len;
                first = false;
            }
        }

        // --- v2 APK Signature Scheme (0x7109871a) ---

        public static byte[] ApplyV2Signature(byte[] zipBytes, SigningIdentity id)
        {
            int eocdOff = FindEocdOffset(zipBytes);
            if (eocdOff < 0) throw new InvalidDataException("ZIP EOCD not found.");

            int cdSize = ReadI32LE(zipBytes, eocdOff + 12);
            int cdOff = ReadI32LE(zipBytes, eocdOff + 16);
            if (cdOff < 0 || cdOff + cdSize != eocdOff)
                throw new InvalidDataException("Invalid ZIP Central Directory.");

            byte[] eocdForHash = new byte[zipBytes.Length - eocdOff];
            Buffer.BlockCopy(zipBytes, eocdOff, eocdForHash, 0, eocdForHash.Length);
            WriteI32LE(eocdForHash, 16, cdOff);

            byte[] topDigest;
            using (MemoryStream chunkDigests = new MemoryStream())
            {
                int totalChunks = 0;
                totalChunks += HashSectionChunks(zipBytes, 0, cdOff, chunkDigests);
                totalChunks += HashSectionChunks(zipBytes, cdOff, cdSize, chunkDigests);
                totalChunks += HashSectionChunks(eocdForHash, 0, eocdForHash.Length, chunkDigests);

                using (SHA256 sha = SHA256.Create())
                {
                    byte[] body = chunkDigests.ToArray();
                    byte[] topIn = new byte[5 + body.Length];
                    topIn[0] = 0x5a;
                    WriteI32LE(topIn, 1, totalChunks);
                    Buffer.BlockCopy(body, 0, topIn, 5, body.Length);
                    topDigest = sha.ComputeHash(topIn);
                }
            }

            byte[] digestItem = Concat(I32LE(SIG_ALG_RSA_SHA256), LenPrefixed(topDigest));
            byte[] digests = LenPrefixed(LenPrefixed(digestItem));
            byte[] certs = LenPrefixed(LenPrefixed(id.CertDer));
            byte[] addAttrs = LenPrefixed(new byte[0]);
            byte[] signedData = Concat(digests, certs, addAttrs);

            byte[] rawSig = SignRsaSha256(id.RsaParams, signedData);
            byte[] sigItem = Concat(I32LE(SIG_ALG_RSA_SHA256), LenPrefixed(rawSig));
            byte[] signatures = LenPrefixed(LenPrefixed(sigItem));
            byte[] pubKey = LenPrefixed(id.PublicKeyX509);

            byte[] signer = LenPrefixed(Concat(LenPrefixed(signedData), signatures, pubKey));
            byte[] signers = LenPrefixed(signer);

            byte[] v2Pair = Concat(I64LE(4L + signers.Length), I32LE(APK_SIG_V2_BLOCK_ID), signers);
            long blockSizeField = (long)v2Pair.Length + 8L + 16L;
            byte[] magic = Encoding.ASCII.GetBytes("APK Sig Block 42");
            byte[] signingBlock = Concat(I64LE(blockSizeField), v2Pair, I64LE(blockSizeField), magic);

            int newCdOff = cdOff + signingBlock.Length;
            byte[] finalEocd = new byte[eocdForHash.Length];
            Buffer.BlockCopy(eocdForHash, 0, finalEocd, 0, finalEocd.Length);
            WriteI32LE(finalEocd, 16, newCdOff);

            byte[] output = new byte[zipBytes.Length + signingBlock.Length];
            int p = 0;
            Buffer.BlockCopy(zipBytes, 0, output, p, cdOff); p += cdOff;
            Buffer.BlockCopy(signingBlock, 0, output, p, signingBlock.Length); p += signingBlock.Length;
            Buffer.BlockCopy(zipBytes, cdOff, output, p, cdSize); p += cdSize;
            Buffer.BlockCopy(finalEocd, 0, output, p, finalEocd.Length);
            return output;
        }

        private static int HashSectionChunks(byte[] data, int offset, int length, MemoryStream outStream)
        {
            int count = 0;
            int pos = offset;
            int end = offset + length;
            using (SHA256 sha = SHA256.Create())
            {
                while (pos < end)
                {
                    int len = Math.Min(CHUNK_SIZE, end - pos);
                    byte[] buf = new byte[5 + len];
                    buf[0] = 0xa5;
                    WriteI32LE(buf, 1, len);
                    Buffer.BlockCopy(data, pos, buf, 5, len);
                    byte[] h = sha.ComputeHash(buf);
                    outStream.Write(h, 0, h.Length);
                    pos += len;
                    count++;
                }
            }
            return count;
        }

        private static int FindEocdOffset(byte[] zip)
        {
            int minOff = Math.Max(0, zip.Length - 65557);
            for (int i = zip.Length - 22; i >= minOff; i--)
            {
                if (zip[i] == 0x50 && zip[i + 1] == 0x4B && zip[i + 2] == 0x05 && zip[i + 3] == 0x06)
                {
                    int commentLen = zip[i + 20] | (zip[i + 21] << 8);
                    if (i + 22 + commentLen == zip.Length) return i;
                }
            }
            return -1;
        }

        // --- X.509 v3, PKCS#7, PKCS#8 & SPKI ASN.1 DER ---

        private static byte[] EncodeSubjectPublicKeyInfo(RSAParameters p)
        {
            byte[] alg = DerSequence(DerOid("1.2.840.113549.1.1.1"), DerNull());
            byte[] rsaPub = DerSequence(DerUnsignedInteger(p.Modulus), DerUnsignedInteger(p.Exponent));
            return DerSequence(alg, DerBitString(rsaPub));
        }

        private static byte[] EncodePkcs8PrivateKey(RSAParameters p)
        {
            byte[] rsaPriv = DerSequence(
                DerSmallInt(0),
                DerUnsignedInteger(p.Modulus),
                DerUnsignedInteger(p.Exponent),
                DerUnsignedInteger(p.D),
                DerUnsignedInteger(p.P),
                DerUnsignedInteger(p.Q),
                DerUnsignedInteger(p.DP),
                DerUnsignedInteger(p.DQ),
                DerUnsignedInteger(p.InverseQ)
            );
            byte[] alg = DerSequence(DerOid("1.2.840.113549.1.1.1"), DerNull());
            return DerSequence(DerSmallInt(0), alg, DerOctetString(rsaPriv));
        }

        private static RSAParameters DecodePkcs8PrivateKey(byte[] pkcs8)
        {
            int idx = 0;
            int[] top = ReadTlv(pkcs8, idx); idx = top[0]; // SEQUENCE
            int[] ver = ReadTlv(pkcs8, idx); idx = ver[0] + ver[1]; // INTEGER 0
            int[] alg = ReadTlv(pkcs8, idx); idx = alg[0] + alg[1]; // AlgorithmIdentifier
            int[] oct = ReadTlv(pkcs8, idx); // OCTET STRING containing PKCS#1 RSAPrivateKey

            int p = oct[0];
            int[] seq = ReadTlv(pkcs8, p); p = seq[0];
            int[] rver = ReadTlv(pkcs8, p); p = rver[0] + rver[1];

            byte[] mod = ReadUnsignedInt(pkcs8, ref p, 256);
            byte[] exp = ReadUnsignedInt(pkcs8, ref p, 0);
            byte[] d = ReadUnsignedInt(pkcs8, ref p, 256);
            byte[] pp = ReadUnsignedInt(pkcs8, ref p, 128);
            byte[] qq = ReadUnsignedInt(pkcs8, ref p, 128);
            byte[] dp = ReadUnsignedInt(pkcs8, ref p, 128);
            byte[] dq = ReadUnsignedInt(pkcs8, ref p, 128);
            byte[] iq = ReadUnsignedInt(pkcs8, ref p, 128);

            return new RSAParameters
            {
                Modulus = mod,
                Exponent = exp,
                D = d,
                P = pp,
                Q = qq,
                DP = dp,
                DQ = dq,
                InverseQ = iq
            };
        }

        private static byte[] ReadUnsignedInt(byte[] data, ref int offset, int padToLen)
        {
            int[] tlv = ReadTlv(data, offset);
            int start = tlv[0];
            int len = tlv[1];
            offset = start + len;
            while (len > 1 && data[start] == 0x00) { start++; len--; }
            if (padToLen > 0 && len < padToLen)
            {
                byte[] padded = new byte[padToLen];
                Buffer.BlockCopy(data, start, padded, padToLen - len, len);
                return padded;
            }
            byte[] outBytes = new byte[len];
            Buffer.BlockCopy(data, start, outBytes, 0, len);
            return outBytes;
        }

        private static byte[] BuildSelfSignedX509(RSAParameters p, byte[] pubSpki, byte[] serial, string cn)
        {
            string safeCn = ToAsciiSafeCn(cn);
            byte[] dn = BuildDn(safeCn);
            byte[] algSha256Rsa = DerSequence(DerOid("1.2.840.113549.1.1.11"), DerNull());
            byte[] notBefore = DerTag(0x17, Encoding.ASCII.GetBytes("250101000000Z"));
            byte[] notAfter = DerTag(0x18, Encoding.ASCII.GetBytes("20550101000000Z"));
            byte[] validity = DerSequence(notBefore, notAfter);

            byte[] tbs = DerSequence(
                DerTag(0xA0, DerSmallInt(2)),
                DerUnsignedInteger(serial),
                algSha256Rsa,
                dn,
                validity,
                dn,
                pubSpki
            );

            byte[] sig = SignRsaSha256(p, tbs);
            return DerSequence(tbs, algSha256Rsa, DerBitString(sig));
        }

        private static byte[] BuildPkcs7SignedData(byte[] sfBytes, SigningIdentity id)
        {
            byte[] algSha256 = DerSequence(DerOid("2.16.840.1.101.3.4.2.1"), DerNull());
            byte[] algRsa = DerSequence(DerOid("1.2.840.113549.1.1.1"), DerNull());
            byte[] rawSig = SignRsaSha256(id.RsaParams, sfBytes);

            byte[] issuerDn = ExtractIssuerFromCert(id.CertDer);
            byte[] sid = DerSequence(issuerDn, DerUnsignedInteger(id.SerialBytes));

            byte[] signerInfo = DerSequence(
                DerSmallInt(1),
                sid,
                algSha256,
                algRsa,
                DerOctetString(rawSig)
            );

            byte[] signedData = DerSequence(
                DerSmallInt(1),
                DerSet(algSha256),
                DerSequence(DerOid("1.2.840.113549.1.7.1")),
                DerTag(0xA0, id.CertDer),
                DerSet(signerInfo)
            );

            return DerSequence(DerOid("1.2.840.113549.1.7.2"), DerTag(0xA0, signedData));
        }

        private static byte[] ExtractIssuerFromCert(byte[] certDer)
        {
            int[] certContent = ReadTlv(certDer, 0);
            int[] tbsContent = ReadTlv(certDer, certContent[0]);
            int p = tbsContent[0];
            if (certDer[p] == 0xA0) { int[] v = ReadTlv(certDer, p); p = v[0] + v[1]; }
            int[] ser = ReadTlv(certDer, p); p = ser[0] + ser[1];
            int[] alg = ReadTlv(certDer, p); p = alg[0] + alg[1];
            int[] iss = ReadTlv(certDer, p);
            int total = (iss[0] + iss[1]) - p;
            byte[] res = new byte[total];
            Buffer.BlockCopy(certDer, p, res, 0, total);
            return res;
        }

        private static int[] ReadTlv(byte[] data, int off)
        {
            int p = off + 1;
            int len = data[p++];
            if ((len & 0x80) != 0)
            {
                int n = len & 0x7F;
                len = 0;
                for (int i = 0; i < n; i++) len = (len << 8) | data[p++];
            }
            return new int[] { p, len };
        }

        private static string ToAsciiSafeCn(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "ApkForge Project";
            StringBuilder sb = new StringBuilder();
            foreach (char c in s)
            {
                if (c >= 32 && c <= 126) sb.Append(c);
            }
            string clean = sb.ToString().Trim();
            if (clean.Length < 2) return "ApkForge Project";
            return clean.Length > 48 ? clean.Substring(0, 48) : clean;
        }

        private static byte[] BuildDn(string cn)
        {
            byte[] cnAttr = DerSet(DerSequence(DerOid("2.5.4.3"), DerUtf8(cn)));
            byte[] orgAttr = DerSet(DerSequence(DerOid("2.5.4.10"), DerUtf8("ApkForge")));
            return DerSequence(cnAttr, orgAttr);
        }

        private static byte[] DerTag(int tag, byte[] content)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                ms.WriteByte((byte)tag);
                if (content.Length < 128) ms.WriteByte((byte)content.Length);
                else if (content.Length < 256) { ms.WriteByte(0x81); ms.WriteByte((byte)content.Length); }
                else if (content.Length < 65536) { ms.WriteByte(0x82); ms.WriteByte((byte)(content.Length >> 8)); ms.WriteByte((byte)(content.Length & 0xFF)); }
                else { ms.WriteByte(0x83); ms.WriteByte((byte)(content.Length >> 16)); ms.WriteByte((byte)((content.Length >> 8) & 0xFF)); ms.WriteByte((byte)(content.Length & 0xFF)); }
                ms.Write(content, 0, content.Length);
                return ms.ToArray();
            }
        }

        private static byte[] DerSequence(params byte[][] items) { return DerTag(0x30, Concat(items)); }
        private static byte[] DerSet(params byte[][] items) { return DerTag(0x31, Concat(items)); }
        private static byte[] DerNull() { return new byte[] { 0x05, 0x00 }; }
        private static byte[] DerSmallInt(int v) { return DerTag(0x02, new byte[] { (byte)v }); }
        private static byte[] DerOctetString(byte[] b) { return DerTag(0x04, b); }
        private static byte[] DerUtf8(string s) { return DerTag(0x0C, Encoding.UTF8.GetBytes(s)); }

        private static byte[] DerBitString(byte[] b)
        {
            byte[] body = new byte[b.Length + 1];
            body[0] = 0x00;
            Buffer.BlockCopy(b, 0, body, 1, b.Length);
            return DerTag(0x03, body);
        }

        private static byte[] DerUnsignedInteger(byte[] bigEndianUnsigned)
        {
            int start = 0;
            while (start < bigEndianUnsigned.Length - 1 && bigEndianUnsigned[start] == 0x00) start++;
            int len = bigEndianUnsigned.Length - start;
            bool needZero = (bigEndianUnsigned[start] & 0x80) != 0;
            byte[] val = new byte[len + (needZero ? 1 : 0)];
            Buffer.BlockCopy(bigEndianUnsigned, start, val, needZero ? 1 : 0, len);
            return DerTag(0x02, val);
        }

        private static byte[] DerOid(string oid)
        {
            string[] parts = oid.Split('.');
            using (MemoryStream ms = new MemoryStream())
            {
                ms.WriteByte((byte)(int.Parse(parts[0]) * 40 + int.Parse(parts[1])));
                for (int i = 2; i < parts.Length; i++)
                {
                    ulong val = ulong.Parse(parts[i]);
                    byte[] tmp = new byte[10];
                    int idx = 9;
                    tmp[idx--] = (byte)(val & 0x7F);
                    val >>= 7;
                    while (val > 0) { tmp[idx--] = (byte)((val & 0x7F) | 0x80); val >>= 7; }
                    ms.Write(tmp, idx + 1, 9 - idx);
                }
                return DerTag(0x06, ms.ToArray());
            }
        }

        private static byte[] LenPrefixed(byte[] data) { return Concat(I32LE(data.Length), data); }

        private static byte[] I32LE(int v)
        {
            return new byte[] { (byte)(v & 0xFF), (byte)((v >> 8) & 0xFF), (byte)((v >> 16) & 0xFF), (byte)((v >> 24) & 0xFF) };
        }

        private static byte[] I64LE(long v)
        {
            byte[] b = new byte[8];
            for (int i = 0; i < 8; i++) b[i] = (byte)((v >> (i * 8)) & 0xFF);
            return b;
        }

        private static int ReadI32LE(byte[] b, int o) { return b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24); }
        private static void WriteI32LE(byte[] b, int o, int v)
        {
            b[o] = (byte)(v & 0xFF);
            b[o + 1] = (byte)((v >> 8) & 0xFF);
            b[o + 2] = (byte)((v >> 16) & 0xFF);
            b[o + 3] = (byte)((v >> 24) & 0xFF);
        }

        private static byte[] Concat(params byte[][] arrays)
        {
            int total = 0;
            for (int i = 0; i < arrays.Length; i++) total += arrays[i].Length;
            byte[] res = new byte[total];
            int p = 0;
            for (int i = 0; i < arrays.Length; i++)
            {
                Buffer.BlockCopy(arrays[i], 0, res, p, arrays[i].Length);
                p += arrays[i].Length;
            }
            return res;
        }

        private static string BytesToHexUpper(byte[] data, bool colons)
        {
            StringBuilder sb = new StringBuilder(data.Length * (colons ? 3 : 2));
            for (int i = 0; i < data.Length; i++)
            {
                if (colons && i > 0) sb.Append(':');
                sb.Append(data[i].ToString("X2"));
            }
            return sb.ToString();
        }

        private static byte[] HexToBytes(string hex)
        {
            string clean = (hex ?? "").Replace(":", "").Replace(" ", "").Trim();
            if ((clean.Length & 1) == 1) clean = "0" + clean;
            byte[] res = new byte[clean.Length / 2];
            for (int i = 0; i < res.Length; i++) res[i] = Convert.ToByte(clean.Substring(i * 2, 2), 16);
            return res;
        }
    }
}
