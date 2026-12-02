using UnityEngine;

public class TownAddress
{
    public string Label;
    public string Street;
    public Color Color;
    public Vector3 Point;
    public bool IsShop;

    public string Full => Label + ", " + Street;
}

public class TownMapLabel
{
    public string Text;
    public Vector2 Position;
}
