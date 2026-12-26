using PodzemelyaIPesiki.ClientCore;

namespace PodzemelyaIPesiki.Client;

public partial class MainPage : ContentPage
{
    public MainPage()
    {
        InitializeComponent();
        // Сообщения из сети приходят в фоне, а менять интерфейс можно только из главного потока
        BindingContext = new MainViewModel(action => MainThread.InvokeOnMainThreadAsync(action));
    }
}
