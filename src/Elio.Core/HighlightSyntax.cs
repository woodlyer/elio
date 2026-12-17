namespace Elio.Core;

/// <summary>
/// The syntax definitions another terminal client ships, word for word where the words are the point: the sets of
/// words that mean a thing went right, a thing went wrong, or that a line is a comment, taken from the rules
/// MobaXterm bundles for shell output, Cisco configurations, Perl and SQL.
/// </summary>
/// <remarks>
/// A definition is a list of rules in the order they are tried, the later ones winning where two mark the same
/// character. Each pattern keeps the text it marks in its first group, so the characters a rule needs around a word
/// to know where the word ends are not colored with it.
/// </remarks>
public static class HighlightSyntax
{
    /// <summary>The colors of the client these came from, brightened for a dark terminal.</summary>
    private const uint Red = 0xFF6060;
    private const uint Green = 0x18ED93;
    private const uint Yellow = 0xDEDC12;
    private const uint Blue = 0x1BBAE9;
    private const uint Magenta = 0xFF7DFF;
    private const uint Cyan = 0x8EDDF4;
    private const uint Grey = 0x8B949E;
    private const uint Orange = 0xFFB86C;

    /// <summary>The definitions there are, by the name saved in the settings, in the order settings offers them.</summary>
    public static IReadOnlyList<(string Id, string Name)> All { get; } =
    [
        ("", "None"),
        ("standard", "Standard keywords: OK, warning, error, information"),
        ("shell", "Unix shell script"),
        ("cisco", "Cisco network configuration"),
        ("perl", "Perl"),
        ("sql", "SQL"),
    ];

    /// <summary>The rules of one definition, or none when the name is not one of them.</summary>
    public static List<HighlightRule> Rules(string? id) => id switch
    {
        // The client's own standard definition is "standard keywords + shell syntax": one preset, both parts.
        "standard" => [.. Standard(), .. Shell()],
        "shell" => Shell(),
        "cisco" => Cisco(),
        "perl" => Perl(),
        "sql" => Sql(),
        _ => [],
    };

    // A word between the characters that can stand next to one, which is how the client's own keyword definitions
    // find their words: the character before may not be a letter or a dash, the one after may not be a letter.
    private static HighlightRule Word(uint color, string alternatives, bool underline = false) => new()
    {
        Pattern = $"(?:^|[^A-Za-z_&-])({alternatives})(?:$|[^A-Za-z_-])",
        Color = color,
        Underline = underline,
    };

    // A word between digits and letters, for the definitions whose words are numbers and addresses.
    private static HighlightRule Numbered(uint color, string alternatives) => new()
    {
        Pattern = $"(?:^|[^A-Za-z0-9_&-])({alternatives})(?:$|[^A-Za-z0-9_-])",
        Color = color,
    };

    private static HighlightRule Comment(uint color, string marker) => new()
    {
        Pattern = $"(^[ \\t]*{marker}.*)",
        Color = color,
    };

    private static HighlightRule Url() => new()
    {
        Pattern = @"[^A-Za-z_&-](http(s)?://[A-Za-z0-9_.&?=%~#{}()@+-]+:?[A-Za-z0-9_./&?=%~#{}()@+-]+)",
        Color = Blue,
        Underline = true,
    };

    /// <summary>What the client calls the standard keywords: the words that say how a line went.</summary>
    private static List<HighlightRule> Standard() =>
    [
        Url(),
        Word(Orange, @"\[\-w[A-Za-z-]+\]|caught signal [0-9]+|cannot|(connection (to (remote host|[a-z0-9.]+) )?)?(closed|terminated|stopped|not responding)|exited|no more [A-Za-z] available|unexpected|(command |binary |file )?not found|ooo?o?o?ps|out of (space|memory)|low (memory|disk)|unknown|disabled|disconnected|deprecated|refused|disconnect(ion)?|advertencia|avvertimento|attention|warnings?|achtung|exclamation|alerts?|warnungs?|advarsel|pedwarn|aviso|varoitus|upozorenje|peringatan|uyari|varning|avertissement|\(ww\)|\(\?\?\)|could not|unable to"),
        Word(Red, @"rejected|session closed|session disconnected|does not match|does not exist|(bad|wrong|incorrect|improper|invalid|unsupported|bad)( file| memory)? (descriptor|alloc(ation)?|addr(ess)?|owner(ship)?|arg(ument)?|param(eter)?|setting|length|filename)|not properly|improperly|(operation |connection |authentication |access |permission )?(denied|disallowed|not allowed|refused|problem|failed|failure|not permitted)|no [A-Za-z]+( [A-Za-z]+)? found|invalid|unsupported|not supported|seg(mentation )?fault|corruption|corrupted|corrupt|overflow|underrun|not ok|unimplemented|unsuccessfull|not implemented|permerrors?|fehlers?|errore|errors?|erreurs?|fejl|virhe|greška|erro|crash|crashed|core dump|fel|\(ee\)|\(ni\)"),
        Word(Red, @"false|no valid signature found|no|ko"),
        Word(Red, @"down|inactive"),
        Word(Red, @"administratively down"),
        Word(Cyan, @"last (failed )?login:|launching|checking|loading|creating|building|important|booting|starting|notice|informational|informationen|informazioni|informação|oplysninger|informations?|info|información|informasi|note|\(ii\)|\(\!\!\)"),
        Word(Green, @"accepted|allowed|enabled|connected|erfolgreich|exitoso|successo|sucedido|framgångsrik|successfully|successful|succeeded|success"),
        Word(Green, @"true|yes|ok"),
        Numbered(Magenta, @"localhost|([1-9]|[1-9][0-9]|1[0-9][0-9]|2[0-4][0-9]|25[0-4])\.([0-9]+\.){2}[0-9]+|null|none"),
    ];

    /// <summary>A shell's own words: comments, variables, control words, and the commands that set one.</summary>
    private static List<HighlightRule> Shell() =>
    [
        Url(),
        Comment(Grey, "#"),
        new() { Pattern = @"[^\\](\$[\?@\$].|\$\(\([^()]+\)\)|\$\{[^\}]+}|\$\[[^]]+\]|\$[A-Za-z_0-9]+)", Color = Yellow },
        new() { Pattern = @"[^\\](\$\([^()]+\)|`[^ `][^`]+`)", Color = Magenta },
        new() { Pattern = @"[^\\](\\(033|e|E)\[(1;)?(0|30|31|32|33|34|35|36)m|/dev/null|\|\||\&\&)", Color = Grey },
        new() { Pattern = @"(?:^|[ ;(])(for(each)?|while|done|if|then|else|elif|fi|case|esac|endif)(?:[ ;)]|$)", Color = Green },
        new() { Pattern = @"(?:^|[ ;])(builtin )?(setenv|export|unset|ulimit|builtin|shopt|unalias|alias|function|echo|printf)(?:[ ;]|$)", Color = Cyan },
    ];

    /// <summary>A network device's words: which port is up, which route or policy is being spoken of.</summary>
    private static List<HighlightRule> Cisco() =>
    [
        Url(),
        Comment(Grey, @"\!"),
        new() { Pattern = @"(^[ \t]*\![^$]*)", Color = Grey },
        Word(Red, @"disabled|unknown|fault|shutdown|disconnected|error|failed|denied|not permitted|disallowed|not allowed|refused|problem|failure|notconnect"),
        Word(Red, @"no"),
        Word(Green, @"enabled|connected|up|yes|ok"),
        new() { Pattern = @"(^[ \t]*(description|(host)?name(if)?|version) .*)", Color = Cyan },
        Numbered(Magenta, @"([0-9a-f]{2}(:|-)){5}[0-9a-f]{2}|localhost|([1-9]|[1-9][0-9]|1[0-9][0-9]|2[0-4][0-9]|25[0-4])\.([0-9]+\.){2}[0-9]+|vlan[0-9]+|([a-z]+thernet|gi)[0-9]+(/[0-9]+)*"),
        Numbered(Cyan, @"policy-map|class|global|logging( event)?|(allocate-)?interface|failover|static|security-level|service(-policy)?|spanning-tree|switchport"),
        Numbered(Cyan, @"\%link-[0-9]+-updown|(allowed )?(private-)?vlan(-range)?|route|access-(list|group)|port-forward|mtu|show|encapsulation|rate-limit|speed|duplex|autoneg|snmp-server|media-type|ip( address)?|monitor( session)?"),
    ];

    /// <summary>Perl's own words.</summary>
    private static List<HighlightRule> Perl() =>
    [
        Url(),
        Comment(Grey, "#"),
        new() { Pattern = @"[^\\](\$[\?@\$].|\$\(\([^()]+\)\)|\$\{[^\}]+}|\$\[[^]]+\]|\$[A-Za-z_0-9]+)", Color = Yellow },
        Word(Magenta, @"exit|unlink|die|use [a-z0-9]+(::[^ ;:]+)*|each|exists|keys|values|tie|tied|untie|binmode|close|closedir|eof|fileno|getc|printf|readdir|readline|readpipe|select|stat|tell|telldir|write"),
        Word(Yellow, @"=>|switch|eq|ne|gt|lt|ge|le|cmp|not|and|or|xor|err|defined|undef|and|or|not|bless|ref|chdir|delete|find|rmdir|rename|mkdir|open|print|my|local|our|chomp|chop|chr|crypt|index|lcfirst|lc|length|ord|pack|reverse|rindex|sprintf|substr|ucfirst|uc|split|splice|unshift|shift|push|pop|split|join|grep|map|sort"),
        Word(Cyan, @"sigtrap|subs|vars|warnings|utf8|byte|base|fields|import|alarm"),
        Word(Green, @"elsif|unless|else|if|while|foreach|for|until|continue|do|begin|end|check|init|goto|return|last|next|redo"),
    ];

    /// <summary>The words of SQL, and of the tools that speak it.</summary>
    private static List<HighlightRule> Sql() =>
    [
        Word(Red, @"error|warning|cancel|disable|drop|abort|after|asc|attach|before|begin|cascade|cluster|conflict|copy|cross|database|deferred|delimiters|desc|detach|each|end|explain|fail|for|full|ignore|immediate|initially|inner|instead|key|left|match|natural|of|offset|outer|pragma|raise|replace|restrict|right|row|statement|temp|temporary|trigger|vacuum|view|cancelled"),
        Word(Green, @"enable|mysql|postgresql|postgre|oracle|server|database|db|ok|successful|success"),
        Word(Cyan, @"lock|unlock|databases|dump|echo|exit|explain|header|help|indices|mode|mode insert|nullvalue|output|output stdout|prompt|quit|read|separator|show|schema|tables|timeout|width|default|notnull|not null|null|not|auto_increment"),
        Word(Magenta, @"charset|engine|table|dumping|dropping|_rowid_|main|oid|rowid|sqlite_master|sqlite_temp_master"),
        Word(Green, @"if exists|inner join|alter|all|and|as|between|by|case|collate|commit|constraint|create|deferrable|delete|distinct|else|except|foreign|from|glob|group|having|check|in|index|insert|intersect|into|is|isnull|join|like|limit|on|or|order|primary|references|rollback|select|set|then|transaction|union|unique|update|using|values|when|where"),
    ];
}
