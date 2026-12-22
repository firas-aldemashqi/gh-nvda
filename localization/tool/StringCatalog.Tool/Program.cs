using StringCatalog;

var options = new Dictionary<string, string>(StringComparer.Ordinal);
var command = args.Length > 0 ? args[0] : "help";

for (var i = 1; i < args.Length; i++)
{
    if (args[i].StartsWith("--", StringComparison.Ordinal) && i + 1 < args.Length)
    {
        options[args[i][2..]] = args[++i];
    }
}

string Required(string name) =>
    options.TryGetValue(name, out var value) ? value : throw new CatalogError("GHSTR103", $"--{name} is required");

try
{
    switch (command)
    {
        case "validate":
        {
            var catalog = Catalog.Load(Required("input"));
            var glossary = Glossary.Load(options.GetValueOrDefault("glossary", string.Empty));
            var errors = catalog.Validate(glossary).ToList();
            var warnings = new List<string>();

            if (options.TryGetValue("sources", out var sources) && Directory.Exists(sources))
            {
                var rootName = options.GetValueOrDefault("root", "Ar");
                var (missing, unused) = SourceScanner.Check(sources, rootName, catalog);
                errors.AddRange(missing.Select(m => new CatalogError("GHSTR010", $"key used in code but absent from the catalog: {m}")));
                warnings.AddRange(unused.Select(u => $"GHSTR011: key defined but never used: {u}"));
            }

            foreach (var warning in warnings)
            {
                Console.WriteLine(warning);
            }

            foreach (var error in errors)
            {
                Console.Error.WriteLine(error.Message);
            }

            Console.WriteLine($"validate: {catalog.Entries.Count} keys, {errors.Count} errors, {warnings.Count} warnings");
            return errors.Count == 0 ? 0 : 1;
        }

        case "generate":
        {
            var catalog = Catalog.Load(Required("input"));
            var glossary = Glossary.Load(options.GetValueOrDefault("glossary", string.Empty));
            var errors = catalog.Validate(glossary).ToList();
            if (errors.Count > 0)
            {
                foreach (var error in errors)
                {
                    Console.Error.WriteLine(error.Message);
                }

                return 1;
            }

            Generator.Write(Required("out"), options.GetValueOrDefault("root", "Ar"), catalog);
            Console.WriteLine($"generate: wrote {catalog.Entries.Count} keys to {Required("out")}");
            return 0;
        }

        case "glossary":
        {
            Glossary.WriteMarkdown(Required("out"), Required("input"));
            Console.WriteLine($"glossary: wrote {Required("out")}");
            return 0;
        }

        default:
            Console.WriteLine("""
                StringCatalog.Tool - Arabic string catalog for the GitHub client

                  validate --input <strings.ar.json> [--glossary <glossary.ar.json>] [--sources <dir>] [--root Ar]
                  generate --input <strings.ar.json> --out <dir> [--root Ar]
                  glossary --input <glossary.ar.json> --out <glossary.md>
                """);
            return command == "help" ? 0 : 2;
    }
}
catch (CatalogError error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
