namespace KubaToolKit.Modules.Interpreter.Config;

// One <param name="..." value="..." level="N"/> entry from a PAX
// "merge" file -- level says which layer this value came from (a
// higher level overrides a lower one when the device merges its own
// shared/product/project/user/forced config files into one).
public class ConfigParam
{
    public required string Name { get; init; }

    public required string Value { get; init; }

    public int? Level { get; init; }

    public string LevelLabel =>
        Level switch
        {
            0 => "0 - Default",
            1 => "1 - Product",
            2 => "2 - Project",
            4 => "4 - User",
            5 => "5 - Forced",
            null => "",
            _ => Level.Value.ToString()
        };
}
