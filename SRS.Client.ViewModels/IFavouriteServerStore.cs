using System.Collections.Generic;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.Favourites;

public interface IFavouriteServerStore
{
    /// <summary>Throws if there are some, but they can't be read.</summary>
    IEnumerable<ServerAddress> LoadFromStore();

    bool SaveToStore(IEnumerable<ServerAddress> addresses);
}