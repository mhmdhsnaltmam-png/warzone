using System;
using System.Security.Cryptography;
using UnityEngine;

namespace WarZone
{
    internal static class CollectionLocks
    {
        // Local unlocks only. Never send the code or its verifier in network messages.
        static readonly string[] Checks = {
            "ig/VuW7kWxNMEqr+LI8UzZGpS/BELgaHsuThDegT9ZH0MNvBKkVavgvKdOsWECDM",
            "/Aaj2+cMV/TDLiUUpAy6Vb4ACIwhzSTqWCHQrUyX6FMGVqlugGaW+Cw3YL3mw/uX",
            "VVgeF3wRMJRNqcEwEBjYYCM/RClqvrgI1S19NkGjVpcnAxdCwtklj6NdwzlJHMIB",
            "2z/S5UVwHnUkZy4v7sZSYxNNEC0M70MhoIMsIjj5Al0S/nO+JyLAjIQyltxeHDSO",
            "OSGujfOVCfhvfxl6cOspa/vBo3X4e17gGDlzHP/adGBA+lYLchcbjbGCmi1116XA",
            "4Pjq5YoJKhaXcQzjfE+lRRMyQY7Y5RbyHi7ZuU3wW0QM86LeKhizXP8VeC5ZLt2R",
            "4kJaeIfaSUKZj+2G/qzL/dQrh57LZcI7Rev/2u/pLMPygPpFMRP8m95pjFnmlHwP",
            "AEe4jx0qlsTuoQJpISksklYGFwATeVUvFmzSrkeD8v8BDXs4/dKIgJm+YLrZk40v",
            "GILG5/65uzGRswfYsYtJSi/J2GonVk11k4/m9ON9Alt4tUznjzy5sayoesRbGuhL",
            "k3PjMkOew5ODVd/+V0BejpFm2FK8GkIv17Xk5HJG4wW6fd/MamYmdXqkP4+Jweh8",
            "5FodLgemLuxNm80ZmXcVic+pGoIIIEghNHeRmLnFHteLOlTAe7+CgI5jexDdFp5b",
            "7P0E8M1BIcMt4hH0CxwhFPhjpbkdjEoOx+i0MdGX7MntMPH7I/sgOrzlRWlvi4DT",
            "QKrXiJzvTTsVQurUGEzHAj5wXZWCS3cyUpFH4R+yIcTw29hsWcigi2KxW07ND9Yv",
            "ZYBCV3o2JOm10QI+slkGJL9481nklULHemg2W3f0Qf2R2Z9CEBCpTBwhKHb+3FT3",
            "WE0WrqcKh2STjEycuXE9QWLxSeZPkAG2qdngduB/gEIMTHqTq7JA59pdpt+xAZ7G",
            "sqmGVbGkUTt4BN5+2exCOMJZwbRORcCMNl2U2SSdpwIinvmQQYQUmnPJDUOpcn64",
            "HjTdSCIC3lrOsXyHzcxkPOtVV5lDuxeebpiWFmELboWwVh1oUS8WIY79v34FmCdz",
            "eFJeAMNlqfB2KOyn5pF12MBz3zrvQ5IrXC1ZFaf67MMuodU2ppzOqCEFuwRB5P7N",
            "uz6YU9k7j2Pka3UKSkUIwSIsiu/9Lj9KCAfHWrbUSM7L9hEt+3v+gJSyqUfbq7r4",
            "9hgqfMLeo7TNvNTpGYwKD4tGhq+m9HK1p1sr6ihFFc/MdPo/inVv3uTtx+knSmOU"
        };

        static string Key(int n) => "drop.unlock." + Checks[n].Substring(0,12);
        internal static bool IsOpen(int n) => PlayerPrefs.GetInt(Key(n),0)==1;
        internal static void Save(int n)
        {
            PlayerPrefs.SetInt(Key(n),1);
            PlayerPrefs.Save();
        }

        internal static bool Matches(int n, string pin)
        {
            byte[] record = Convert.FromBase64String(Checks[n]);
            byte[] salt = new byte[16];
            Array.Copy(record,salt,16);
            using (var kdf = new Rfc2898DeriveBytes(pin,salt,150000,HashAlgorithmName.SHA256))
            {
                var key = kdf.GetBytes(32);
                int diff = 0;
                for (int i=0;i<32;i++) diff |= key[i]^record[i+16];
                Array.Clear(key,0,key.Length);
                return diff==0;
            }
        }
    }
}
