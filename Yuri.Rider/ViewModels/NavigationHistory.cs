using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Yuri.Rider.ViewModels;

/// <summary>A place in a document where the caret stood: what Back and Forward go to.</summary>
/// <param name="DocumentPath">The document's full path.</param>
/// <param name="Line">The caret's line, counting from 1.</param>
/// <param name="Column">The caret's column, counting from 1.</param>
public sealed record NavigationLocation(string DocumentPath, int Line, int Column);

/// <summary>
/// Where the person went in the open project, one place after the other, as a browser keeps its pages: each place
/// the caret came to rest on is added at the end, and Back and Forward move along them. A place passed on the way
/// (the caret stayed under <see cref="StayDelay" />) is not kept, and two on the same line of the same document are
/// one: the later of the two. Going somewhere new ends what Forward could go to, as in a browser.
/// </summary>
public sealed partial class NavigationHistory : ObservableObject {
    /// <summary>How long the caret has to stay on a place for it to be remembered.</summary>
    public static readonly TimeSpan StayDelay = TimeSpan.FromMilliseconds(300);

    /// <summary>How many places are kept; the oldest go first.</summary>
    private const int MaxPlaces = 200;

    /// <summary>Counts the stay at the place the caret came to last; it starts again at every move.</summary>
    private readonly DispatcherTimer _timer;

    /// <summary>The places, oldest first.</summary>
    private readonly List<NavigationLocation> _places = [];

    /// <summary>Where the person is among the places; -1 before there are any.</summary>
    private int _position = -1;

    /// <summary>The place the caret came to last, which it has not stayed on long enough yet.</summary>
    private NavigationLocation? _pending;

    /// <summary>Creates an empty history.</summary>
    public NavigationHistory() {
        _timer = new DispatcherTimer { Interval = StayDelay };
        _timer.Tick += OnStayed;
    }

    /// <summary>Whether Back has a place to go to.</summary>
    [ObservableProperty]
    public partial bool CanGoBack { get; private set; }

    /// <summary>Whether Forward has a place to go to.</summary>
    [ObservableProperty]
    public partial bool CanGoForward { get; private set; }

    /// <summary>The place Back goes to; null when there is none.</summary>
    public NavigationLocation? BackPlace => _position > 0 ? _places[_position - 1] : null;

    /// <summary>The place Forward goes to; null when there is none.</summary>
    public NavigationLocation? ForwardPlace => _position >= 0 && _position + 1 < _places.Count ? _places[_position + 1] : null;

    /// <summary>
    /// Notes that the caret came to <paramref name="place" />: the place is remembered once the caret stayed there
    /// (<see cref="StayDelay" />). A place come to before that is forgotten in its favor.
    /// </summary>
    /// <param name="place">Where the caret is.</param>
    public void Note(NavigationLocation place) {
        _timer.Stop();
        if (Current == place) {
            // the place the person is at in the history (where Back or Forward went): nothing new to remember
            _pending = null;
            return;
        }

        _pending = place;
        _timer.Start();
    }

    /// <summary>
    /// Remembers the place the caret is on now at once, where it is one to remember: called before the person goes
    /// somewhere else (go to definition, Back, Forward, another document), so that the place it goes from is kept.
    /// </summary>
    public void Flush() => Remember(_pending);

    /// <summary>Moves one place back (-1) or forward (1): that place is where the person is now.</summary>
    /// <param name="step">-1 for Back, 1 for Forward.</param>
    public void Move(int step) {
        int position = _position + step;
        if (position < 0 || position >= _places.Count) {
            return;
        }

        _position = position;
        Changed();
    }

    /// <summary>Forgets <paramref name="place" />: it cannot be shown any more. The person is at the place before it.</summary>
    /// <param name="place">The place that is gone.</param>
    public void Forget(NavigationLocation place) {
        int index = _places.IndexOf(place);
        if (index < 0) {
            return;
        }

        _places.RemoveAt(index);
        if (_position >= index) {
            _position--;
        }

        Changed();
    }

    /// <summary>The place the person is at in the history; null before the first one.</summary>
    private NavigationLocation? Current => _position >= 0 && _position < _places.Count ? _places[_position] : null;

    /// <summary>The caret stayed on the place it came to: it is remembered.</summary>
    private void OnStayed(object? sender, EventArgs e) => Remember(_pending);

    private void Remember(NavigationLocation? place) {
        _pending = null;
        _timer.Stop();
        if (place is null || Current == place) {
            return;
        }

        if (Current is { } current && current.DocumentPath == place.DocumentPath && current.Line == place.Line) {
            // the same line of the same document: one place, the later of the two
            _places[_position] = place;
        } else {
            if (_position < _places.Count - 1) {
                // going somewhere else: what Forward could go to no longer follows from here
                _places.RemoveRange(_position + 1, _places.Count - _position - 1);
            }

            _places.Add(place);
            if (_places.Count > MaxPlaces) {
                _places.RemoveAt(0);
            }

            _position = _places.Count - 1;
        }

        Changed();
    }

    /// <summary>Says whether Back and Forward have a place to go to, and which.</summary>
    private void Changed() {
        CanGoBack = BackPlace is not null;
        CanGoForward = ForwardPlace is not null;
        OnPropertyChanged(nameof(BackPlace));
        OnPropertyChanged(nameof(ForwardPlace));
    }
}
