using Godot;

public partial class GardenGrowthPreview : Control
{
    [Export] public Color FreeColor {get;set;} = new("#a6c99a");
    [Export] public Color BlockedColor {get;set;} = new("#e58484");
    internal Main Game {get;set;} = null!;
    public override void _Process(double delta) { if (IsVisibleInTree()) QueueRedraw(); }
    public override void _Draw()
    {
        if (Game?.GardenPreview() is not {} preview) return;
        var (item,grid,board)=preview;
        if (!board.SlotsByCell.TryGetValue(item.Origin,out var origin)) return;
        var transform=GetGlobalTransform().AffineInverse()*origin.GetGlobalTransform();
        foreach(var offset in GardenerPlants.MatureShape(item))
        {
            var color=grid.CanPlace(new[]{offset},item.Origin,item) ? FreeColor : BlockedColor;
            var p=transform*((Vector2)offset*origin.Size);
            var size=transform.BasisXform(origin.Size);
            var rect=new Rect2(p+Vector2.One,size-Vector2.One*2);
            var corners=new[]{rect.Position,rect.Position+new Vector2(rect.Size.X,0),rect.End,rect.Position+new Vector2(0,rect.Size.Y)};
            for(int edge=0;edge<4;edge++) DrawDashedLine(corners[edge],corners[(edge+1)%4],color,2,5);
        }
    }
}
