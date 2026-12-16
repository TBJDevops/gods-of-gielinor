using System.Security.Cryptography;
using Pantheon.Release;

// Used by tools/release/release.ps1.
//   new-key                prints a new release key (PEM)
//   public-key             prints the public half of the key in RELEASE_KEY, as the launcher wants it
//   pack --game DIR --launcher FILE --out DIR --version 0.8.0 --build 12 --pack-url URL      signs with the key in RELEASE_KEY
string Arg(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : throw new ArgumentException(name + " is missing"); }
RSA Key()
{
    var rsa = RSA.Create();
    rsa.ImportFromPem(Environment.GetEnvironmentVariable("RELEASE_KEY") ?? throw new InvalidOperationException("RELEASE_KEY is not set"));
    return rsa;
}
try
{
    switch (args.FirstOrDefault())
    {
        case "new-key":
            using (var rsa = RSA.Create(3072)) Console.WriteLine(rsa.ExportPkcs8PrivateKeyPem());
            return 0;
        case "public-key":
            using (var rsa = Key())
            {
                var p = rsa.ExportParameters(false);
                if (Convert.ToHexString(p.Exponent!) != "010001") throw new InvalidOperationException("the launcher expects the exponent 65537");
                Console.WriteLine(Convert.ToBase64String(p.Modulus!));
            }
            return 0;
        case "pack":
            using (var rsa = Key())
            {
                var (files, plain, packed) = Packer.Pack(Arg("--game"), Arg("--launcher"), Arg("--out"), Arg("--version"), long.Parse(Arg("--build")), Arg("--pack-url"), rsa);
                Console.WriteLine($"{files} files, {plain >> 20} MB, packed {packed >> 20} MB");
            }
            return 0;
        default:
            Console.Error.WriteLine("new-key | public-key | pack");
            return 2;
    }
}
catch (Exception e) when (e is ArgumentException or InvalidOperationException or IOException or CryptographicException)
{
    Console.Error.WriteLine(e.Message);
    return 1;
}
