using System.IO;
using System.Windows.Forms;
using VatSysExtensions.Core.Configuration;

namespace HoldPlugin;

/// <summary>
///     The key that initiates and cancels a hold. The key is saved in a file in the root of the vatSys
///     profile, thus each profile has its own key.
/// </summary>
public class KeySettings
{
    public static readonly Keys DefaultHoldKey = Keys.F8;

    const string FileName = "HoldKey.txt";

    Keys? _holdKey;

    // vatSys can make the plugin before it loads the profile. Thus, read the file at the first use after the profile
    // loads, and not in the constructor.
    public Keys HoldKey
    {
        get
        {
            if (_holdKey is { } holdKey)
                return holdKey;

            if (!TryGetFilePath(out var filePath))
                return DefaultHoldKey;

            _holdKey = Load(filePath);
            return _holdKey.Value;
        }
        set
        {
            if (!TryGetFilePath(out var filePath))
                throw new InvalidOperationException("Cannot save the hold key, because no vatSys profile is loaded");

            File.WriteAllText(filePath, value.ToString());
            _holdKey = value;
        }
    }

    static bool TryGetFilePath(out string filePath)
    {
        filePath = string.Empty;
        if (!ProfileDirectoryResolver.TryGetProfileDirectory(out var profileDirectory))
            return false;

        filePath = Path.Combine(profileDirectory.FullName, FileName);
        return true;
    }

    static Keys Load(string filePath)
    {
        if (!File.Exists(filePath))
            return DefaultHoldKey;

        return Enum.TryParse<Keys>(File.ReadAllText(filePath).Trim(), out var key)
            ? key
            : DefaultHoldKey;
    }
}
