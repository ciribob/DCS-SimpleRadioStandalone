using System;
using System.Reflection;
using System.Threading;
using WeakEvent;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Settings
{
    public class ObservableSettingsStore<StoreKey>
    {
        public sealed class SettingChangedEventArgs : EventArgs
        {
            public SettingChangedEventArgs(StoreKey key, object value)
            {
                Key = key;
                Value = value;
            }
            public StoreKey Key { get; init; }
            public object Value { get; init; }
        }

        private readonly WeakEventSource<SettingChangedEventArgs> _source = new();
        public event EventHandler<SettingChangedEventArgs> OnSettingChanged
        {
            add { _source.Subscribe(value); }
            remove { _source.Unsubscribe(value); }
        }

        protected void Notify(StoreKey key, object value)
        {
            _source.Raise(this, new(key, value));
        }
    }
}
