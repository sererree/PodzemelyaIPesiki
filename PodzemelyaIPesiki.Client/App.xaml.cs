namespace PodzemelyaIPesiki.Client;

public partial class App : Application
{
    public App() => InitializeComponent();

    protected override Window CreateWindow(IActivationState? activationState) =>
        new(new MainPage()) { Title = "Подземелья и пёсики", Width = 1280, Height = 820 };
}
