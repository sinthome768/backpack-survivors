using System.Collections.Generic;
using Godot;

public partial class PulseBolt : Node2D
{
    private const float Speed = 520f;
    private Vector2 _direction;
    private decimal _damage;
    private float _rangeLeft;
    private Knockback _knockback;
    private HashSet<Enemy>? _volleyHits;

    internal GamblerShot? CardShot { get; set; }
    internal bool IsPellet => _volleyHits != null;

    internal void Launch(Vector2 muzzle, Vector2 direction, decimal damage, float range,
        Knockback knockback, HashSet<Enemy>? volleyHits, bool card = false)
    {
        _volleyHits = volleyHits;
        GetNode<Sprite2D>("Card").Visible = card;
        GetNode<Polygon2D>("Body").Visible = !IsPellet && !card;
        GetNode<Polygon2D>("Tip").Visible = !IsPellet && !card;
        GetNode<Polygon2D>("Pellet").Visible = IsPellet;
        Position = muzzle;
        _direction = direction;
        Rotation = _direction.Angle();
        _damage = damage;
        _rangeLeft = range;
        _knockback = knockback;
    }

    // Returns true when the bolt hits or reaches its maximum range.
    internal bool Advance(float dt, IReadOnlyList<Enemy> enemies, out Enemy? hit)
    {
        float step = Mathf.Min(Speed * dt, _rangeLeft);
        float firstContact = step;
        hit = null;
        foreach (var enemy in enemies)
        {
            if (!enemy.IsTargetable) continue;
            Vector2 offset = enemy.Position - Position;
            float along = offset.Dot(_direction);
            float across = offset.Cross(_direction);
            float chordSquared = enemy.HitRadius * enemy.HitRadius - across * across;
            if (chordSquared < 0) continue;
            float halfChord = Mathf.Sqrt(chordSquared);
            if (along + halfChord < 0) continue;
            float entry = Mathf.Max(0, along - halfChord);
            if (entry > firstContact) continue;
            firstContact = entry;
            hit = enemy;
        }

        Position += _direction * firstContact;
        if (hit != null)
        {
            bool firstHit = _volleyHits == null || _volleyHits.Add(hit);
            if (CardShot == null) hit.Hit(_damage, _direction, firstHit ? _knockback : default);
            return true;
        }
        _rangeLeft -= step;
        return _rangeLeft <= 0;
    }
}
