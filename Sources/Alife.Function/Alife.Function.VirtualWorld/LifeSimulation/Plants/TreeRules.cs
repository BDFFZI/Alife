namespace Alife.Function.LifeSimulation;

internal sealed record TreeSpecies(string Name, string Sapling, string Seed, string Asset, string SeedAsset,
    int Width, int Height, string? Fruit = null, Harvest? Timber = null);

internal static partial class InteractionRules
{
    // 成树、树苗、种子、树图标、种子图标、宽、高、果实
    internal static readonly Harvest Timber = new(180, 8, 12);
    internal static readonly TreeSpecies[] Trees = [
        new("橡树", "橡树苗", "橡子", "oak", "acorn", 152, 148, Timber: new(300, 15, 20)),
        new("椰子树", "椰树苗", "椰子种子", "palm", "palm-seed", 132, 156, "椰子"),
        new("苹果树", "苹果树苗", "苹果种子", "apple-tree", "apple-seed", 138, 145, "苹果"),
        new("梨树", "梨树苗", "梨种子", "pear-tree", "pear-seed", 136, 143, "梨"),
        new("橙子树", "橙子树苗", "橙子种子", "orange-tree", "orange-seed", 128, 132, "橙子"),
        new("桃树", "桃树苗", "桃子种子", "peach-tree", "peach-seed", 134, 139, "桃子")
    ];
}
