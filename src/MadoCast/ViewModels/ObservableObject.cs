using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MadoCast.ViewModels
{
    /// <summary>MVVM の小さな基底クラス（内部設計 2 章: 外部ライブラリを使わない）。</summary>
    public abstract class ObservableObject : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected bool Set<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            OnPropertyChanged(propertyName);
            return true;
        }

        protected void OnPropertyChanged([CallerMemberName] string propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        /// <summary>計算で求めるプロパティをまとめて知らせる。</summary>
        protected void OnPropertiesChanged(params string[] propertyNames)
        {
            foreach (var name in propertyNames) OnPropertyChanged(name);
        }
    }
}
