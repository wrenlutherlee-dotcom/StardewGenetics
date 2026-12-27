using System.Security.Cryptography;
using System.Text;

namespace StardewGenetics.CropDocs;

internal static class Program
{
    private const string RelativeOutput = "Docs/Other/Player/CROPS.md";

    private static int Main(string[] args)
    {
        try
        {
            bool check = false;
            string? output = null;
            for (int index = 0; index < args.Length; index++)
            {
                switch (args[index])
                {
                    case "--check":
                        check = true;
                        break;
                    case "--output":
                    case "-o":
                        if (index + 1 >= args.Length)
                            throw new CropDocsException("--output requires a path.");
                        output = args[++index];
                        break;
                    case "--help":
                    case "-h":
                        PrintUsage();
                        return 0;
                    default:
                        throw new CropDocsException($"Unknown argument '{args[index]}'. Use --help for usage.");
                }
            }

            string repoRoot = FindRepositoryRoot();
            string outputPath = output == null
                ? Path.Combine(repoRoot, RelativeOutput)
                : Path.IsPathRooted(output) ? output : Path.Combine(repoRoot, output);
            var analysis = OfficialDataLoader.Load(repoRoot);
            string content = CropDocumentRenderer.Render(analysis);
            byte[] generated = new UTF8Encoding(false).GetBytes(content);
            string sha = Convert.ToHexString(SHA256.HashData(generated));

            if (check)
            {
                if (!File.Exists(outputPath))
                {
                    Console.Error.WriteLine(
                        $"CROP_DOCS_CHECK_FAILED: generated document is missing at '{DisplayPath(repoRoot, outputPath)}'.");
                    return 1;
                }
                byte[] existing = File.ReadAllBytes(outputPath);
                if (!existing.AsSpan().SequenceEqual(generated))
                {
                    Console.Error.WriteLine(
                        $"CROP_DOCS_CHECK_FAILED: '{DisplayPath(repoRoot, outputPath)}' differs from generated output. " +
                        $"Run `dotnet run --project tools/CropDocs -c Release -- --output {RelativeOutput.Replace('\\', '/')}` " +
                        "from the repository root.");
                    return 1;
                }
                Console.WriteLine($"CROP_DOCS_CHECK_OK: {DisplayPath(repoRoot, outputPath)} " +
                    $"({generated.Length} bytes, {LineCount(content)} lines, SHA-256 {sha}).");
                return 0;
            }

            string? directory = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            string temporary = outputPath + ".tmp-" + Environment.ProcessId.ToString();
            File.WriteAllBytes(temporary, generated);
            File.Move(temporary, outputPath, true);
            Console.WriteLine($"CROP_DOCS_GENERATED: {DisplayPath(repoRoot, outputPath)} " +
                $"({generated.Length} bytes, {LineCount(content)} lines, SHA-256 {sha}).");
            return 0;
        }
        catch (CropDocsException exception)
        {
            Console.Error.WriteLine("CROP_DOCS_ERROR: " + exception.Message);
            return 1;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"CROP_DOCS_ERROR: {exception.GetType().Name}: {exception.Message}");
            return 1;
        }
    }

    private static void PrintUsage()
    {
        Console.WriteLine("CropDocs — deterministic generator for Docs/Other/Player/CROPS.md");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  dotnet run --project tools/CropDocs -c Release --");
        Console.WriteLine("  dotnet run --project tools/CropDocs -c Release -- --check");
        Console.WriteLine("  dotnet run --project tools/CropDocs -c Release -- --output <path>");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine("  --check         Generate in memory and compare byte-for-byte; do not write.");
        Console.WriteLine("  --output PATH  Write or check a different path (relative to repository root).");
        Console.WriteLine("  --help          Show this help.");
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AGENTS.md")) &&
                Directory.Exists(Path.Combine(directory.FullName, "StardewGenetics.Base")))
                return directory.FullName;
            directory = directory.Parent;
        }
        throw new CropDocsException(
            "Repository root could not be located. Run the tool from a checkout containing AGENTS.md and StardewGenetics.Base.");
    }

    private static string DisplayPath(string root, string path) =>
        Path.GetRelativePath(root, path).Replace('\\', '/');

    private static int LineCount(string text) =>
        text.Length == 0 ? 0 : text.Count(character => character == '\n');
}
