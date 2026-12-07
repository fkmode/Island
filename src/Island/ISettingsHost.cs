using System.Collections.Generic;
using System.Threading.Tasks;

namespace Island;

public sealed record SourceInfo(string Id, string Name, string State, bool Enabled);

/// Ce que la fenêtre de réglages demande à l'application (elle ne touche ni la pilule ni Windows directement).
public interface ISettingsHost
{
    void SettingChanged(string key);
    bool TrySetHotkey(int id, string combo);
    bool HotkeyActive(int id);
    void Replay();
    IReadOnlyList<SourceInfo> Sources();
    void SetSourceEnabled(string id, bool enabled);
    string UpdateStatus();
    Task<string> CheckUpdatesAsync();
    void Quit();
}
