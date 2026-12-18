using System;
using System.Security.Cryptography;

namespace WarZone.Net
{
    // Only the public verifier and a password-encrypted PKCS#1 parameter bundle ship.
    internal static class PowerKey
    {
        const string Public = "yYxsmG/8MSxpu/E59lMVOWunLaDVyA/W7mUTyTjSEdjZ4MRzZ6tgFtAHf8QwbQy2pkEmU74jYPC+AaniXINjvzhRxH3L0ozNpudl79HAMCjMLemh0qMmwkiEQ1N2Y3IPSa5KRis1ZloDxQyT2MySBK10kpgx2Bng0xOw4W2yjU78w+h79Ys8+vbF9IS5C4HQJQX5UDXvrh4tqo9Wqi2R3tVtqaivQ9Fv6mYPprm5sOAllErdN3DaLXGnHpBuHrkpSRtC2yKUjiyXpXe4/4k5lOXLkHwUoKBE4taB8KuU/cbW1lXD04KeX+Nabu00dpwDdwQM/ZlAR46qbjq5dimCSQ==";
        const string Box = "HR4ZoVag0nzaEIDd8GAec1Wy8jVnzWWBlQa9CdIMN+KhMTLGqQMRFM5ZMh4d5lyA/QNWB/E7/hVr1HMpFmoxE4wMVuL48hb9fKvi4qpcLR0Owx0wLdSKUtxOSkmSVmYnYFwEVBVhr4rAR/GNpePb2abRP4JvuHjoR/ylbcr2N9o4jVZiM+jZ2GIiFPZnDWcoSCLnyoouUTI3Od8qjt/A/F579iNAY8Np/M+TxZMjnZoJ1mnlqadOCeFTWD+fDRjzWmZDvVDGkMhNl3/iuGyvTO3sxg7d/ukBiU6hcapvw0NbkSmPYD3xX3e37pB8ZTCD+dAml9aXloFBOJNQ4uDHryQNPry07075mQztLIpZ0pLzA+Q541kUl7X6/jSV/39ZjYHQCqCb3+6Yer2gEC/ZkIZBTY4ZLgRp08KMJE7RNHP4cEl3faqi4orXOU8mf8Jo8EWnMvkn3z87GW0gGjOZYPBYBqvLmM2itj0li6Yeijrpv3R9EqIkmQWuM73CPiP754AmtYp5CIGuZtgYIE+cO7FIsjiadQNmgiiyvjpuuyBqcZgCrIxljXVGwK1lJ+/SmnMGIdauzR3bL7pRU5QL3uF8Pc2rWQWo/8X/3u9NxinShePRDobDfwjaSNsBGSAtdpGisPMvYDtvgq5flrxsx+MlubAhHAIFWj+oBDq3PeZ8F10JoKbtqvPSmfuLxwrigDyBm4xB0i3Qdr4OZiV7U6QzP+x3b3/9dt5Ik2v6ucjsYdWwadxxRGu5hVl7LwLADwU+DTWoqOpBV0cyglP/RmIvQpkT73Rtchh8FCqKxi3HScOhBf8UoTGSsdUESrAHlP4ggVvYchIpQgZ4PPTD5DEzvhsEqKKhN8lO/V5nnNYgWDFS1gi5m8A8avdB+pFQDqZY4gm5nyDoRZ8yawTPiebEhzeIX6TweEjfY8lTaRzBKuY1igdHb0hXBrUSSPR5wRy7B47hi3XLFuoarrl979oZ5aiZm/RMOiaki9p+5cSeb6Bb4BD6U5vNR+/VPusmIGRaJ9gnn9ja1GVto3wF005uuciQ1RpuqTtEtTIuC0MYb6+2U99QTOkDUPgChWbR8nee9yjuNsEn1q5eknqmuGbJoCE+Rar5ia8N5D5WWe2hIxbGk3rlLN+CDVyl1n+Itnz9KaEnnfbRCrtet1TCTP91iLfAUYT7teVpSdsBp14LPq8uExbrYdICLCct7xNQnehq98N8UwzqqzyXi7qjv431UEI7zlnnOlgcOahDGw5/NznmqxyrAPz34d3O7m9N4PyftPNoIqOw4py22ET73w==";
        static RSAParameters Verifier() => new RSAParameters {
            Modulus=Convert.FromBase64String(Public), Exponent=new byte[]{1,0,1} };

        internal static RSA Unlock(string password)
        {
            byte[] input=Convert.FromBase64String(Box);
            byte[] salt=new byte[16],iv=new byte[16],clear=null;
            Buffer.BlockCopy(input,0,salt,0,16);
            Buffer.BlockCopy(input,16,iv,0,16);
            RSA result=null;
            try
            {
                using(var kdf=new Rfc2898DeriveBytes(password,salt,150000,HashAlgorithmName.SHA256))
                using(var aes=Aes.Create())
                using(var decrypt=aes.CreateDecryptor(kdf.GetBytes(32),iv))
                    clear=decrypt.TransformFinalBlock(input,32,input.Length-32);
                if(clear.Length!=928) return null;
                using(var hash=SHA256.Create())
                {
                    var checksum=hash.ComputeHash(clear,0,896);
                    int diff=0;
                    for(int i=0;i<32;i++) diff|=checksum[i]^clear[896+i];
                    if(diff!=0) return null;
                }
                var p=Verifier();
                p.D=Slice(clear,0,256); p.P=Slice(clear,256,128); p.Q=Slice(clear,384,128);
                p.DP=Slice(clear,512,128); p.DQ=Slice(clear,640,128); p.InverseQ=Slice(clear,768,128);
                result=RSA.Create();
                result.ImportParameters(p);
                if(Verify(salt,Sign(result,salt))) return result;
            }
            catch(CryptographicException) { }
            finally { if(clear!=null) Array.Clear(clear,0,clear.Length); }
            result?.Dispose();
            return null;
        }
        static byte[] Slice(byte[] a,int start,int n)
        {
            byte[] b=new byte[n]; Buffer.BlockCopy(a,start,b,0,n); return b;
        }
        internal static byte[] Sign(RSA key,byte[] data) =>
            key.SignData(data,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        internal static bool Verify(byte[] data,byte[] proof)
        {
            try
            {
                using(var key=RSA.Create())
                {
                    key.ImportParameters(Verifier());
                    return key.VerifyData(data,proof,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
                }
            }
            catch(CryptographicException) { return false; }
        }
    }
}
