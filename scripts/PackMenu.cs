using Godot;
using System;
using System.Linq;

public partial class PackMenu : Control
{
    private const int Step = 100;
    private static readonly Vector2 Origin = new(340, 196);
    private static readonly Vector2I Board = new(6, 4);

    private Piece[] _pieces = [];
    private Piece? _selected, _held, _hover;
    private Vector2 _press, _pointer;
    private Vector2I _grip, _originalCell;
    private int _originalTurn;
    private bool _dragging;
    private Control _update = null!;
    internal event Action? Hovered;
    internal event Action? Confirmed;

    private bool Locked => !IsVisibleInTree() || _update.Visible || GetParent<Main>().InputLocked;
    private static Vector2I Grid(Vector2 point) => (Vector2I)((point - Origin) / Step).Floor();

    private sealed class Piece
    {
        internal readonly Button Button;
        private readonly Control[] _views, _outlines;
        private readonly Vector2I[][] _shapes;
        private readonly Vector2I[] _sizes;
        internal Vector2I Cell { get; private set; }
        internal int Turn { get; private set; }
        internal int Next => (Turn + 1) % _shapes.Length;
        internal Vector2I Size => _sizes[Turn];
        internal Control Outline => _outlines[Turn];
        internal Vector2I[] Shape(int turn) => _shapes[turn];
        internal bool Contains(Vector2I cell) => Array.IndexOf(Shape(Turn), cell - Cell) >= 0;

        internal Piece(Button button, params string[] rows)
        {
            Button = button;
            Cell = Grid(button.Position);
            _views = button.GetChildren().OfType<Control>().ToArray();
            _outlines = _views.Select(view => view.GetNode<Control>("Outline")).ToArray();
            Turn = Array.FindIndex(_views, view => view.Visible);
            _shapes = new Vector2I[_views.Length][];
            _sizes = new Vector2I[_views.Length];
            var cells = rows.SelectMany((row, y) => Enumerable.Range(0, row.Length)
                .Where(x => row[x] == '#').Select(x => new Vector2I(x, y))).ToArray();
            for (int turn = 0; turn < _views.Length; turn++)
            {
                _shapes[turn] = cells;
                int bottom = cells.Max(c => c.Y);
                _sizes[turn] = new Vector2I(cells.Max(c => c.X) + 1, bottom + 1);
                cells = cells.Select(c => new Vector2I(bottom - c.Y, c.X)).ToArray();
            }
        }

        internal void Place(Vector2I cell, int turn)
        {
            if (Turn != turn)
            {
                _views[Turn].Hide();
                Turn = turn;
                _views[Turn].Show();
                Button.Size = (Vector2)Size * Step;
            }
            Cell = cell;
            Button.Position = Origin + (Vector2)cell * Step;
        }
    }

    public override void _Ready()
    {
        _update = GetNode<Control>("UpdateStatus");
        _pieces = [
            new(GetNode<Button>("Play"), "###", "##."),
            new(GetNode<Button>("Codex"), "##", "#."),
            new(GetNode<Button>("History"), "##", "#."),
            new(GetNode<Button>("Settings"), "##"),
            new(GetNode<Button>("Quit"), "#")
        ];
        foreach (var piece in _pieces)
        {
            piece.Button.FocusEntered += Refresh;
            piece.Button.FocusExited += Refresh;
            piece.Button.Pressed += () => Confirmed?.Invoke();
        }
        VisibilityChanged += Reset;
        _update.VisibilityChanged += Reset;
        GetWindow().FocusExited += Reset;
        MouseExited += () => SetHover(null);
        Reset();
    }

    private Piece? At(Vector2 point)
    {
        var cell = Grid(point);
        return Array.Find(_pieces, item => !item.Button.Disabled && item.Contains(cell));
    }

    private bool Fits(Piece item, Vector2I origin, int turn)
    {
        foreach (var offset in item.Shape(turn))
        {
            var cell = origin + offset;
            if (cell.X < 0 || cell.Y < 0 || cell.X >= Board.X || cell.Y >= Board.Y) return false;
            foreach (var other in _pieces)
                if (other != item && other.Contains(cell)) return false;
        }
        return true;
    }

    private void Refresh()
    {
        foreach (var piece in _pieces)
        {
            bool moving = _dragging && _held == piece;
            bool invalid = moving && !Fits(piece, piece.Cell, piece.Turn);
            piece.Button.ZIndex = moving ? 3 : _selected == piece ? 2 : 1;
            piece.Button.Modulate = invalid ? new Color(1, .5f, .48f, .85f)
                : piece == _hover ? new Color(1.04f, 1.04f, 1.04f) : Colors.White;
            piece.Outline.Visible = moving || _selected == piece ||
                (_selected == null && !_dragging && piece.Button.HasFocus(ignoreHiddenFocus: true));
        }
    }

    private void Reset()
    {
        _held?.Place(_originalCell, _originalTurn);
        _selected = _held = _hover = null;
        _dragging = false;
        Refresh();
    }

    private void SetHover(Piece? item)
    {
        if (_hover == item) return;
        _hover = item;
        if (item != null && !_dragging) Hovered?.Invoke();
        Refresh();
    }

    private void Press(Vector2 point)
    {
        _press = _pointer = point;
        _held = At(point);
        if (_held == null) { Reset(); return; }
        _held.Button.GrabFocus(hideFocus: true);
        _originalCell = _held.Cell;
        _originalTurn = _held.Turn;
        _grip = Grid(point) - _originalCell;
    }

    private void Move(Vector2 point)
    {
        _pointer = point;
        if (_held == null || (!_dragging && _press.DistanceSquaredTo(point) <= 36))
        {
            SetHover(At(point));
            return;
        }
        _dragging = true;
        _selected = _hover = null;
        var cell = (Grid(point) - _grip).Clamp(Vector2I.One - _held.Size, Board - Vector2I.One);
        _held.Place(cell, _held.Turn);
        Refresh();
    }

    private void Release(Vector2 point)
    {
        var item = _held;
        if (item == null) return;
        Move(point);
        _held = null;
        if (_dragging)
        {
            if (!Fits(item, item.Cell, item.Turn) || !new Rect2(Origin, (Vector2)Board * Step).HasPoint(point))
                item.Place(_originalCell, _originalTurn);
            _dragging = false;
        }
        else if (At(point) == item)
        {
            if (_selected == item)
            {
                Reset();
                item.Button.EmitSignal(BaseButton.SignalName.Pressed);
                return;
            }
            _selected = item;
        }
        Refresh();
    }

    private void Rotate(Piece? item)
    {
        if (item == null || item.Next == item.Turn) return;
        int next = item.Next;
        if (item == _held)
        {
            // Keep the grabbed cell under the pointer, including the two-way domino.
            _grip = new Vector2I(item.Size.Y - 1 - _grip.Y, _grip.X);
            item.Place(item.Cell, next);
            _dragging = true;
            Move(_pointer);
            return;
        }

        // Try the current location first, then the nearest free position.
        var options = from y in Enumerable.Range(0, Board.Y)
                      from x in Enumerable.Range(0, Board.X)
                      let cell = new Vector2I(x, y)
                      where Fits(item, cell, next)
                      orderby cell.DistanceSquaredTo(item.Cell)
                      select cell;
        foreach (var cell in options)
        {
            item.Place(cell, next);
            break;
        }
        _selected = item;
        Refresh();
    }

    // The version button and update dialog receive their own GUI events first.
    public override void _GuiInput(InputEvent input)
    {
        if (Locked) return;
        switch (input)
        {
            case InputEventMouseMotion motion:
                Move(motion.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } click:
                if (click.Pressed) Press(click.Position);
                else Release(click.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true } right:
                _pointer = right.Position;
                Rotate(_held ?? At(_pointer) ?? _selected);
                break;
            default: return;
        }
        AcceptEvent();
    }

    public override void _Input(InputEvent input)
    {
        if (input is not InputEventKey { Pressed: true, Echo: false } key || Locked) return;
        if (key.Keycode == Key.R) Rotate(_held ?? _selected ?? _hover);
        else if (key.Keycode == Key.Escape) Reset();
        else return;
        GetViewport().SetInputAsHandled();
    }
}
