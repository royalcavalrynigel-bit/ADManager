using System;
using System.Globalization;
using System.Threading;
using System.Windows.Markup;

namespace Modern {
// Select one language before constructing any views. Status filters and labels
// must use the same language for the lifetime of the running session.
internal static partial class Ui {
    internal static bool English {get; private set;}
    internal static void Initialize(string language){
        English=language=="en";
        var culture=CultureInfo.GetCultureInfo(English?"en-US":"ru-RU");
        Thread.CurrentThread.CurrentUICulture=culture;
        CultureInfo.DefaultThreadCurrentUICulture=culture;
    }
    internal static string T(string label){
        if(!English||String.IsNullOrEmpty(label))return label;
        string key=label.Trim(' '),translated;
        if(!EnglishText.TryGetValue(key,out translated))return label;
        if(key.Length==label.Length)return translated;
        int offset=label.IndexOf(key,StringComparison.Ordinal);
        return label.Substring(0,offset)+translated+label.Substring(offset+key.Length);
    }
    // Only canonicalize known application tokens, never paths or directory names.
    static string Canonical(string value,string[] keys){
        foreach(var key in keys)if(EnglishText[key]==value)return key;
        return value;
    }
    static readonly string[] PathKeys={"Профиль владельца","Рабочий стол","Документы","Загрузки"};
    static readonly string[] DeviceKeys={"Компьютер","Сервер","Принтер","Ноутбук","Маршрутизатор","Коммутатор"};
    internal static string PathKey(string value){return Canonical(value,PathKeys);}
    internal static string DeviceKey(string value){return Canonical(value,DeviceKeys);}
    internal static string DeviceLabel(string value){
        string key=DeviceKey(value);
        return Array.IndexOf(DeviceKeys,key)>=0?T(key):value;
    }
}
public sealed class TrExtension : MarkupExtension {
    readonly string label;
    public TrExtension(string label){this.label=label;}
    public override object ProvideValue(IServiceProvider provider){return Ui.T(label);}
}
}
