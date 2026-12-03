using OsuHelper.Core.Models;

namespace OsuHelper.Core.Interfaces;

public interface ISettingsStore
{
    AppSettings LoadSettings();
    void SaveSettings(AppSettings settings);
    OAuthTokenCache? LoadTokenCache();
    void SaveTokenCache(OAuthTokenCache tokenCache);
    void ClearTokenCache();
}
