
using PodzemelyaIPesiki.ClientCore;
using PodzemelyaIPesiki.Shared;

namespace PodzemelyaIPesiki.Client.Views;

/// <summary>Отрисовка подземелья и анимации. Игровой логики здесь нет.</summary>
public partial class GameView : ContentView
{
    private readonly Dictionary<(int, int), View> _cells = [];
    private HashSet<(int, int, string?)> _shown = [];
    private MainViewModel? _vm;
    private double _size = 150;
    private int _left, _top;
    private bool _narrow, _celebrated;

    // Карточка героя
    private Grid? _heroPreviewOverlay;
    private Image? _heroPreviewImage;
    private Label? _heroPreviewName;
    private Label? _heroPreviewClass;
    private Label? _heroPreviewAttack;
    private Label? _heroPreviewDefense;
    private Label? _heroPreviewAbility;

    // Универсальный просмотр карт крупным планом
    private Grid? _cardPreviewOverlay;
    private Image? _cardPreviewImage;

    public GameView()
    {
        InitializeComponent();
        CreateHeroPreview();
        CreateCardPreview();
        SizeChanged += (_, _) => Adapt();
    }

    private void CreateHeroPreview()
    {
        _heroPreviewImage = new Image
        {
            HeightRequest = 220,
            Aspect = Aspect.AspectFit
        };

        _heroPreviewName = new Label
        {
            FontSize = 26,
            FontAttributes = FontAttributes.Bold,
            HorizontalTextAlignment = TextAlignment.Center,
            TextColor = Colors.White
        };

        _heroPreviewClass = new Label
        {
            FontSize = 18,
            HorizontalTextAlignment = TextAlignment.Center,
            TextColor = Color.FromArgb("#D8C5FF")
        };

        _heroPreviewAttack = new Label
        {
            FontSize = 24,
            TextColor = Colors.White
        };

        _heroPreviewDefense = new Label
        {
            FontSize = 17,
            TextColor = Colors.White
        };

        _heroPreviewAbility = new Label
        {
            FontSize = 16,
            TextColor = Colors.White
        };

        var closeButton = new Button
        {
            Text = "✕",
            WidthRequest = 45,
            HorizontalOptions = LayoutOptions.End
        };

        closeButton.Clicked += (_, _) =>
        {
            if (_heroPreviewOverlay != null)
                _heroPreviewOverlay.IsVisible = false;
        };

        var content = new VerticalStackLayout
        {
            Spacing = 12,
            Children =
            {
                closeButton,
                _heroPreviewImage,
                _heroPreviewName,
                _heroPreviewClass,
                new Label
                {
                    Text = "Атака",
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Colors.White
                },
                _heroPreviewAttack,
                _heroPreviewDefense,
                new Label
                {
                    Text = "Особая способность",
                    FontAttributes = FontAttributes.Bold,
                    TextColor = Colors.White
                },
                _heroPreviewAbility
            }
        };

        var card = new Border
        {
            BackgroundColor = Color.FromArgb("#29243A"),
            Stroke = Color.FromArgb("#B99BEA"),
            StrokeThickness = 2,
            Padding = 20,
            MaximumWidthRequest = 420,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Content = content
        };

        _heroPreviewOverlay = new Grid
        {
            BackgroundColor = Color.FromArgb("#BB000000"),
            Padding = 20,
            IsVisible = false,
            ZIndex = 100,
            Children = { card }
        };

        Grid.SetColumnSpan(_heroPreviewOverlay, 3);
        Grid.SetRowSpan(_heroPreviewOverlay, 3);

        RootGrid.Children.Add(_heroPreviewOverlay);
    }



    private void CreateCardPreview()
    {
        _cardPreviewImage = new Image
        {
            Aspect = Aspect.AspectFit,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center
        };

        var close = new Button
        {
            Text = "✕",
            WidthRequest = 48,
            HeightRequest = 44,
            HorizontalOptions = LayoutOptions.End
        };
        close.Clicked += (_, _) =>
        {
            if (_cardPreviewOverlay != null)
                _cardPreviewOverlay.IsVisible = false;
        };

        var card = new Border
        {
            BackgroundColor = Color.FromArgb("#211B19"),
            Stroke = Color.FromArgb("#D8B35A"),
            StrokeThickness = 2,
            Padding = 12,
            MaximumWidthRequest = 900,
            MaximumHeightRequest = 900,
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center,
            Content = new Grid
            {
                RowDefinitions =
                {
                    new RowDefinition(GridLength.Auto),
                    new RowDefinition(GridLength.Star)
                },
                Children =
                {
                    close,
                    _cardPreviewImage
                }
            }
        };
        Grid.SetRow(_cardPreviewImage, 1);

        _cardPreviewOverlay = new Grid
        {
            BackgroundColor = Color.FromArgb("#E6000000"),
            Padding = 18,
            IsVisible = false,
            ZIndex = 200,
            Children = { card }
        };

        Grid.SetColumnSpan(_cardPreviewOverlay, 3);
        Grid.SetRowSpan(_cardPreviewOverlay, 3);
        RootGrid.Children.Add(_cardPreviewOverlay);
    }

    private void ShowCardPreview(ImageSource? source)
    {
        if (source == null || _cardPreviewImage == null ||
            _cardPreviewOverlay == null)
            return;

        _cardPreviewImage.Source = source;
        _cardPreviewOverlay.IsVisible = true;
        _cardPreviewOverlay.ZIndex = 200;
    }

    private void OnCardImageTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Image image)
            ShowCardPreview(image.Source);
    }

    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();

        if (BindingContext is not MainViewModel vm || vm == _vm)
            return;

        _vm = vm;
        vm.BoardChanged += DrawBoard;
        vm.WalkAnimation = WalkAsync;

        vm.PropertyChanged += async (_, _) =>
        {
            if (vm.ShowResults == _celebrated)
                return;

            _celebrated = vm.ShowResults;

            if (_celebrated)
                await CelebrateAsync();
        };
    }

    // Узкое окно: панели располагаются друг под другом
    private void Adapt()
    {
        var narrow = Width is > 0 and < 900;

        if (narrow == _narrow)
            return;

        _narrow = narrow;

        RootGrid.ColumnDefinitions = narrow
            ? new ColumnDefinitionCollection(
                new ColumnDefinition(GridLength.Star))
            : new ColumnDefinitionCollection(
                new ColumnDefinition(new GridLength(260)),
                new ColumnDefinition(GridLength.Star),
                new ColumnDefinition(new GridLength(300)));

        RootGrid.RowDefinitions = narrow
            ? new RowDefinitionCollection(
                new RowDefinition(new GridLength(160)),
                new RowDefinition(GridLength.Star),
                new RowDefinition(new GridLength(260)))
            : new RowDefinitionCollection(
                new RowDefinition(GridLength.Star));

        View[] panels = [LeftPanel, Center, RightPanel];

        for (var i = 0; i < panels.Length; i++)
        {
            Grid.SetColumn(panels[i], narrow ? 0 : i);
            Grid.SetRow(panels[i], narrow ? i : 0);
        }

        foreach (var overlay in new[] { _heroPreviewOverlay, _cardPreviewOverlay })
        {
            if (overlay == null) continue;
            Grid.SetColumn(overlay, 0);
            Grid.SetRow(overlay, 0);
            Grid.SetColumnSpan(overlay, narrow ? 1 : 3);
            Grid.SetRowSpan(overlay, narrow ? 3 : 1);
        }
    }

    private void OnZoomIn(object? sender, EventArgs e) => Zoom(20);
    private void OnZoomOut(object? sender, EventArgs e) => Zoom(-20);

    private void Zoom(int delta)
    {
        _size = Math.Clamp(_size + delta, 80, 260);
        DrawBoard();
    }

    private Rect CellRect(int x, int y) =>
        new((x - _left) * _size, (y - _top) * _size, _size, _size);

    private void DrawBoard()
    {
        var cells = _vm?.CellViews() ?? [];

        BoardLayout.Children.Clear();
        _cells.Clear();

        if (cells.Count == 0)
        {
            _shown = [];
            return;
        }

        _left = cells.Min(c => c.X);
        _top = cells.Min(c => c.Y);

        BoardLayout.WidthRequest =
            (cells.Max(c => c.X) - _left + 1) * _size;

        BoardLayout.HeightRequest =
            (cells.Max(c => c.Y) - _top + 1) * _size;

        foreach (var cell in cells)
        {
            var view = BuildCell(cell);

            AbsoluteLayout.SetLayoutBounds(view, CellRect(cell.X, cell.Y));
            BoardLayout.Children.Add(view);

            if (cell.Ghost)
                continue;

            _cells[(cell.X, cell.Y)] = view;

            if (!_shown.Contains((cell.X, cell.Y, cell.Image)))
                _ = AppearAsync(view);
        }

        _shown = cells
            .Where(c => !c.Ghost)
            .Select(c => (c.X, c.Y, c.Image))
            .ToHashSet();
    }

    private View BuildCell(CellView cell)
    {
        var grid = new Grid();

        if (cell.Image != null)
        {
            grid.Add(new Image
            {
                Source = cell.Image,
                Rotation = cell.Rotation * 90,
                Aspect = Aspect.Fill,
                Opacity = cell.Ghost ? 0.45 : 1
            });
        }
        else
        {
            grid.Add(new BoxView
            {
                Color = Color.FromArgb("#60000000"),
                Margin = 8
            });
        }

        if (cell.Ghost)
        {
            grid.Add(new Border
            {
                Stroke = Colors.LimeGreen,
                StrokeThickness = 3,
                BackgroundColor = Colors.Transparent,
                InputTransparent = true
            });
        }

        for (var side = 0; side < 4; side++)
        {
            if ((cell.Broken & (1 << side)) == 0)
                continue;

            var horizontal = side % 2 == 0;

            grid.Add(new BoxView
            {
                Color = Colors.OrangeRed,
                WidthRequest = horizontal ? _size * 0.4 : 8,
                HeightRequest = horizontal ? 8 : _size * 0.4,
                HorizontalOptions = side == 1
                    ? LayoutOptions.End
                    : side == 3
                        ? LayoutOptions.Start
                        : LayoutOptions.Center,
                VerticalOptions = side == 0
                    ? LayoutOptions.Start
                    : side == 2
                        ? LayoutOptions.End
                        : LayoutOptions.Center
            });
        }

        if (cell.Paw != null)
        {
            grid.Add(new Image
            {
                Source = cell.Paw,
                WidthRequest = _size * 0.36,
                HeightRequest = _size * 0.36,
                Margin = 4,
                HorizontalOptions = LayoutOptions.End,
                VerticalOptions = LayoutOptions.End
            });
        }

        if (cell.RouteIndex > 0)
        {
            grid.Add(new Label
            {
                Text = cell.RouteIndex.ToString(),
                TextColor = Colors.Black,
                BackgroundColor = Colors.Gold,
                FontAttributes = FontAttributes.Bold,
                WidthRequest = 26,
                HeightRequest = 26,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center,
                HorizontalOptions = LayoutOptions.Start,
                VerticalOptions = LayoutOptions.Start
            });
        }

        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
            await _vm!.TapCellAsync(cell.X, cell.Y);

        grid.GestureRecognizers.Add(tap);

        return grid;
    }

    private void OnPlayerPortraitClicked(object? sender, EventArgs e)
    {
        // Кнопка находится поверх карточки игрока внутри DataTemplate,
        // поэтому её BindingContext — именно PlayerRow этой карточки.
        if (sender is not Button button || button.BindingContext is not PlayerRow player)
            return;

        var hero = Heroes.All.FirstOrDefault(h =>
            string.Equals(h.Name, player.Hero, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(h.Id.ToString(), player.Hero, StringComparison.OrdinalIgnoreCase));

        // Окно открываем даже при несовпадении названия героя:
        // это позволяет увидеть карточку и не оставляет нажатие без ответа.
        _heroPreviewImage!.Source = player.Image;
        _heroPreviewName!.Text = hero?.Name ?? player.Hero;
        _heroPreviewClass!.Text = hero?.Class ?? "Персонаж";
        _heroPreviewAttack!.Text = hero == null
            ? "Атака: данные не найдены"
            : string.Join("   ", hero.Attack.Select(Names.Icon));
        _heroPreviewDefense!.Text = hero == null
            ? "Защита: данные не найдены"
            : $"Защита: {hero.Defense}";
        _heroPreviewAbility!.Text = hero?.Ability ?? "Описание способности не найдено.";

        if (_cardPreviewOverlay != null)
            _cardPreviewOverlay.IsVisible = false;

        _heroPreviewOverlay!.IsVisible = true;
        _heroPreviewOverlay.ZIndex = 1000;
        RootGrid.InputTransparent = false;
    }

    // Анимация 1: новая комната влетает на поле
    private static async Task AppearAsync(View view)
    {
        view.Scale = 0.2;
        view.Rotation = -180;
        view.Opacity = 0;

        await Task.WhenAll(
            view.ScaleToAsync(1, 450, Easing.SpringOut),
            view.RotateToAsync(0, 450, Easing.CubicOut),
            view.FadeToAsync(1, 250));
    }

    // Анимация 2: пёсик идёт по комнатам
    private async Task WalkAsync(ExitWalkMessage walk)
    {
        var player = _vm?.State?.Players
            .FirstOrDefault(p => p.Id == walk.PlayerId);

        if (player?.Hero is not { } hero || walk.Events.Count == 0)
            return;

        WalkLabel.Text = $"{player.Nickname} выходит из подземелья…";

        var first = walk.Events[0];
        var start = CellRect(first.X, first.Y);

        var pawn = new Image
        {
            Source = $"paw_{hero.ToString().ToLowerInvariant()}.png",
            InputTransparent = true
        };

        AbsoluteLayout.SetLayoutBounds(
            pawn,
            new Rect(
                start.X + _size * 0.2,
                start.Y + _size * 0.2,
                _size * 0.6,
                _size * 0.6));

        BoardLayout.Children.Add(pawn);

        foreach (var step in walk.Events)
        {
            await pawn.TranslateToAsync(
                (step.X - first.X) * _size,
                (step.Y - first.Y) * _size,
                350,
                Easing.CubicInOut);

            if (_cells.TryGetValue((step.X, step.Y), out var cell))
            {
                await cell.ScaleToAsync(1.12, 100);
                await cell.ScaleToAsync(1, 100);
            }

            var note = new Label
            {
                Text = step.Text,
                TextColor = Colors.White,
                BackgroundColor = Color.FromArgb("#D0000000"),
                HorizontalTextAlignment = TextAlignment.Center,
                Padding = 3,
                InputTransparent = true
            };

            var at = CellRect(step.X, step.Y);

            AbsoluteLayout.SetLayoutBounds(
                note,
                new Rect(at.X, at.Y + _size * 0.6, _size, 44));

            BoardLayout.Children.Add(note);

            await note.TranslateToAsync(0, -_size * 0.4, 600, Easing.CubicOut);

            BoardLayout.Children.Remove(note);
        }

        await pawn.FadeToAsync(0, 250);
        BoardLayout.Children.Remove(pawn);

        WalkLabel.Text = "";
    }

    // Анимация 3: салют из лапок
    private async Task CelebrateAsync()
    {
        ResultsPanel.Scale = 0.1;
        await ResultsPanel.ScaleToAsync(1, 700, Easing.SpringOut);

        var falls = new List<Task>();

        for (var i = 0; i < 28; i++)
        {
            var hero = Heroes.All[
                Random.Shared.Next(Heroes.All.Length)]
                .Id.ToString().ToLowerInvariant();

            var paw = new Image
            {
                Source = $"paw_{hero}.png"
            };

            AbsoluteLayout.SetLayoutBounds(
                paw,
                new Rect(
                    Random.Shared.NextDouble() * Math.Max(Width - 40, 1),
                    -50,
                    40,
                    40));

            Confetti.Children.Add(paw);

            var time = (uint)Random.Shared.Next(1600, 3200);

            falls.Add(paw.TranslateToAsync(0, Height + 100, time, Easing.CubicIn));
            falls.Add(paw.RotateToAsync(Random.Shared.Next(-360, 360), time));
        }

        for (var i = 0; i < 3; i++)
        {
            await Medal.ScaleToAsync(1.25, 180);
            await Medal.ScaleToAsync(1, 180);
        }

        await Task.WhenAll(falls);
        Confetti.Children.Clear();
    }
}
