namespace KaraokeLightingController;

public sealed record LightingOptions(
    LightingCommand Command,
    string Title,
    string Artist,
    string FilePath,
    string CoverUrl,
    LightingConfiguration Configuration)
{
    public string Host => Configuration.Output.ArtNetHost;
    public ushort Universe => Configuration.Output.ArtNetUniverse;

    public static LightingOptions Parse(string[] args)
    {
        return Parse(args, LightingConfiguration.Load());
    }

    public static LightingOptions Parse(string[] args, LightingConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(configuration);

        LightingCommand command = args.Length == 0 ? LightingCommand.Blackout : LightingCommand.Manual;
        string title = "Manual lighting test";
        string artist = "No artist supplied";
        string filePath = string.Empty;
        string coverUrl = string.Empty;
        string host = configuration.Output.ArtNetHost;
        ushort universe = configuration.Output.ArtNetUniverse;
        int optionStart = 0;

        if (args.Length == 0)
        {
            return Blackout(configuration);
        }

        if (args[0].Equals("blackout", StringComparison.OrdinalIgnoreCase))
        {
            return Blackout(configuration);
        }
        else if (args[0].Equals("photobooth", StringComparison.OrdinalIgnoreCase))
        {
            return new LightingOptions(
                LightingCommand.Photobooth,
                "Photobooth",
                string.Empty,
                string.Empty,
                string.Empty,
                configuration);
        }
        else if (args[0].Equals("spot", StringComparison.OrdinalIgnoreCase))
        {
            return new LightingOptions(
                LightingCommand.Spot,
                "Spot",
                string.Empty,
                string.Empty,
                string.Empty,
                configuration);
        }
        else if (args.Length > 0 && args[0].Equals("manual", StringComparison.OrdinalIgnoreCase))
        {
            command = LightingCommand.Manual;
            optionStart = 1;
        }
        else if (args.Length > 0 &&
            (args[0].Equals("karaoke", StringComparison.OrdinalIgnoreCase) ||
             args[0].Equals("music", StringComparison.OrdinalIgnoreCase)))
        {
            if (args.Length < 4)
            {
                return Blackout(configuration);
            }

            command = args[0].Equals("karaoke", StringComparison.OrdinalIgnoreCase)
                ? LightingCommand.Karaoke
                : LightingCommand.Music;
            artist = args[1];
            title = args[2];
            filePath = args[3];
            optionStart = 4;

            // Digital Center supplies coverurl as the fifth positional value.
            if (args.Length > 4 && !args[4].StartsWith("--", StringComparison.Ordinal))
            {
                coverUrl = args[4];
                optionStart = 5;
            }

            bool validSharedFallback = string.IsNullOrWhiteSpace(filePath) &&
                DigitalCenterSharedTrack.TryParse(coverUrl, command, out _);
            if (string.IsNullOrWhiteSpace(artist) ||
                string.IsNullOrWhiteSpace(title) ||
                (string.IsNullOrWhiteSpace(filePath) && !validSharedFallback))
            {
                return Blackout(configuration);
            }
        }
        else if (args.Length > 0 && !args[0].StartsWith("--", StringComparison.Ordinal))
        {
            return Blackout(configuration);
        }

        for (int index = optionStart; index < args.Length; index++)
        {
            string option = args[index];
            string value = option switch
            {
                "--title" or "--artist" or "--file" or "--cover-url" or "--host" or "--universe"
                    => ReadValue(args, ref index, option),
                _ => throw new ArgumentException($"Unknown option: {option}")
            };

            switch (option)
            {
                case "--title":
                    title = value;
                    break;
                case "--artist":
                    artist = value;
                    break;
                case "--file":
                    filePath = value;
                    break;
                case "--cover-url":
                    coverUrl = value;
                    break;
                case "--host":
                    host = value;
                    break;
                case "--universe":
                    if (!ushort.TryParse(value, out universe) || universe > 32767)
                    {
                        throw new ArgumentException("--universe must be between 0 and 32767.");
                    }
                    break;
            }
        }

        configuration = configuration with
        {
            Output = configuration.Output with
            {
                ArtNetHost = host,
                ArtNetUniverse = universe
            }
        };
        return new LightingOptions(command, title, artist, filePath, coverUrl, configuration);
    }

    private static LightingOptions Blackout(LightingConfiguration configuration)
    {
        return new LightingOptions(
            LightingCommand.Blackout,
            "Blackout",
            string.Empty,
            string.Empty,
            string.Empty,
            configuration);
    }

    private static string ReadValue(string[] args, ref int index, string option)
    {
        if (++index >= args.Length)
        {
            throw new ArgumentException($"Missing value after {option}.");
        }

        return args[index];
    }

}
