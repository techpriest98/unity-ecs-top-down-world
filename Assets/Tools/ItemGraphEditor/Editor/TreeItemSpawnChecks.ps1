$ErrorActionPreference = 'Stop'
$fixture = Get-Content (Join-Path $PSScriptRoot 'HalfBlockProjectionChecks.ps1') -Raw
$fixture = $fixture.Replace('$PSScriptRoot', "'" + $PSScriptRoot.Replace("'", "''") + "'")
Invoke-Expression $fixture.Substring(0, $fixture.IndexOf('Add-Type -TypeDefinition $halfSource'))
$root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
function Read($path) { Get-Content (Join-Path $root $path) -Raw }
$spawn = Read 'Scripts/Items/TreeItemSpawnSystem.cs'
$start = $spawn.IndexOf('    public static class TreeItemPlacement')
$end = $spawn.IndexOf('    [UpdateInGroup', $start)
$utility = 'namespace Game.Items {' + $spawn.Substring($start, $end-$start) + '}'
foreach ($path in 'Scripts/World/Chunks/Components/ChunkColumnData.cs','Scripts/World/Chunks/PlateauLake.cs') {
 $utility += [regex]::Replace((Read $path),'(?m)^using [^;]+;','')
}
$test = @'
public static class TreeItemChecks {
 static void Check(bool value,string message) { if(!value)throw new System.Exception(message); }
 static bool Valid(Game.World.Saving.WorldStateData state) {
  try { typeof(Game.World.Saving.WorldStateStorage).GetMethod("Validate",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic).Invoke(null,new object[]{state,"tree",7u}); return true; }
  catch(System.Reflection.TargetInvocationException e) when(e.InnerException is System.IO.InvalidDataException) { return false; }
 }
 public static string Run() {
  int grass=0, adjacent=0, shifted=0;
  int variants=0, mixed=0, wide=0;
  for(int half=0;half<=1;half++){
  var blocks=new DynamicBuffer<BlockData>(new List<BlockData>(new BlockData[ChunkSettings.BlockCount]));
  var splits=new DynamicBuffer<SplitCellData>(new List<SplitCellData>());
  var columns=new DynamicBuffer<ChunkColumnData>(new List<ChunkColumnData>());
  var surface=new DynamicBuffer<ChunkSurfaceSample>(new List<ChunkSurfaceSample>());
  for(int i=0;i<256;i++){
   columns.Add(new ChunkColumnData{SurfaceHeight=20});
   surface.Add(default);
   for(int y=16;y<20;y++)blocks[ChunkUtility.ToIndex(i%16,y,i/16)]=new BlockData(y==19?BlockId.Turf:BlockId.Stone,10);
   if(half==1)SplitCellUtility.Set(blocks,splits,ChunkUtility.ToIndex(i%16,19,i/16),new CellContents(new BlockPart(BlockId.Turf,10),default));
  }
  int water=0, shrubs=0;
  for(int k=0;k<100 && water==0;k++){
   PlateauLake.Carve(blocks,splits,columns,new int2(k,-3),42,10,new BlockData(BlockId.RiverWater,1),new BlockData(BlockId.Turf,12));
   for(int i=0;i<256;i++){
    int u=i%16,v=i/16;
    TerrainMinimapUtility.UpdateColumn(blocks,splits,surface,u,v,20);
    if(surface[i].Material!=BlockId.RiverWater)continue;
    water++;
    Check(u>0 && u<15 && v>0 && v<15 && surface[i].HeightHalf==40-half,"Lake rim or level");
    Check(columns[i].SurfaceHeight==17 || columns[i].SurfaceHeight==18,"Lake depth");
   }
  }
  for(int i=0;i<256;i++)
   if(surface[i].Material==BlockId.Turf && Game.Items.TreeItemPlacement.HasWillow(new int2(i%16,i/16),42,i,surface))shrubs++;
  Check(water>0 && shrubs>0,"Missing lake or shoreline shrubs");
  for(int i=0;i<256;i++)if(surface[i].Material==BlockId.RiverWater)surface[i]=new ChunkSurfaceSample{Material=BlockId.OceanWater,HeightHalf=38};
  for(int i=0;i<256;i++)Check(!Game.Items.TreeItemPlacement.HasWillow(new int2(i%16,i/16),42,i,surface),"Ocean willow");
  System.Console.WriteLine($"Plateau height {20-half*.5}, freshwater cells {water}, willow sites {shrubs}");
  }
  for(int x=-128;x<128;x++) for(int z=-128;z<128;z++) {
   var cell=new Unity.Mathematics.int2(x,z);
   bool grows=Game.Items.TreeItemPlacement.HasGrass(cell,42);
   Check(grows==Game.Items.TreeItemPlacement.HasGrass(cell,42),"Grass changed on reload");
   if(!grows)continue;
   int variant=Game.Items.TreeItemPlacement.GrassVariant(cell,42);
   Check(variant>=0 && variant<16 && variant==Game.Items.TreeItemPlacement.GrassVariant(cell,42),"Invalid grass variant");
   variants |= 1<<variant;
   var root=Game.Items.TreeItemPlacement.GrassRoot(cell,42);
   var center=(float2)cell+.5f;
   var cut = new float3(root.x,20.58f,root.y);
   Check(Game.Items.TreeItemPlacement.HarvestPosition(15,16,cut).Equals(new float3(center.x,cut.y,center.y)),"Off-center grass bundle");
   Check(Game.Items.TreeItemPlacement.HarvestPosition(19,20,cut).Equals(cut),"Willow moved");
   Check(Game.Items.TreeItemPlacement.RestingRoot(15,cell,root,42,true).Equals(root),"Sleep moved grass");
   Check(Game.Items.TreeItemPlacement.RestingRoot(15,cell,center,42,true).Equals(root),"Centered grass not restored");
   Check(Game.Items.TreeItemPlacement.RestingRoot(19,cell,center,42,true).Equals(Game.Items.TreeItemPlacement.WillowRoot(cell,42)),"Centered willow not restored");
   Check(Game.Items.TreeItemPlacement.RestingRoot(8,cell,root,42,true).Equals(center),"Loose item not centered");
   Check(root.Equals(Game.Items.TreeItemPlacement.GrassRoot(cell,42)),"Grass root changed on reload");
   Check(System.Math.Floor(root.x)==x && System.Math.Floor(root.y)==z,"Grass escaped harvest cell");
   if(System.Math.Abs(root.x-x-.5f)>.1f && System.Math.Abs(root.y-z-.5f)>.1f)shifted++;
   grass++;
   if(System.Math.Abs(root.x-x-.5f)>.3f || System.Math.Abs(root.y-z-.5f)>.3f)wide++;
   var neighbor=new Unity.Mathematics.int2(x+1,z);
   if(Game.Items.TreeItemPlacement.HasGrass(neighbor,42)){
    adjacent++;
    if(variant/4!=Game.Items.TreeItemPlacement.GrassVariant(neighbor,42)/4)mixed++;
   }
  }
  Check(variants==65535,"Missing grass atlas variants");
  Check(shifted>grass/3,"Grass roots still aligned to grid");
  Check(wide>grass/3 && mixed>adjacent/2,"Grass offsets or height variation too small");
  System.Console.WriteLine($"Grass wide offsets: {wide}, adjacent pairs of different heights: {mixed}");
  Check(grass>6553 && grass<19661 && adjacent*2>grass,"Expected clustered grass and clearings");
  System.Console.WriteLine($"Grass on turf: {grass}/65536, adjacent pairs: {adjacent}");
  int large=0,small=0;
  for(int i=0;i<1000;i++) {
   var chunk=new Unity.Mathematics.int2(i%20-10,i/20-25);
   uint hash=Game.Items.TreeItemPlacement.Hash(chunk,1,7);
   Check(hash==Game.Items.TreeItemPlacement.Hash(chunk,1,7),"Nondeterministic population");
   int count=Game.Items.TreeItemPlacement.SmallCount(hash);
   Check(count>=1&&count<=2,"Small branch count");small+=count;
   if(Game.Items.TreeItemPlacement.HasLarge(hash))large++;
   var tree=new Unity.Mathematics.float3(chunk.x*16+7.5f,20,chunk.y*16+7.5f);
   for(int attempt=0;attempt<12;attempt++) {
    var cell=Game.Items.TreeItemPlacement.Candidate(tree,hash,0,attempt);
    var center=new Unity.Mathematics.float2(cell.x+.5f,cell.y+.5f);
    float distance=Unity.Mathematics.math.distance(tree.xz,center);
    Check(distance>.5f&&distance<3.8f,"Candidate not near its tree");
   }
  }
  Check(large>250&&large<420&&small>1400&&small<1600,"Distribution drift");
  var basePosition=new Unity.Mathematics.float3(0,20,0);
  foreach(var material in new[]{Game.World.Blocks.BlockId.Turf,Game.World.Blocks.BlockId.Sand,Game.World.Blocks.BlockId.Stone})
   Check(Game.Items.TreeItemPlacement.ValidSurface(basePosition,.3f,new Unity.Mathematics.float3(2,20.58f,0),material),"Dry half-height support rejected");
  Check(!Game.Items.TreeItemPlacement.ValidSurface(basePosition,.3f,new Unity.Mathematics.float3(2,20.08f,0),Game.World.Blocks.BlockId.OceanWater),"Branch spawned on water");
  Check(!Game.Items.TreeItemPlacement.ValidSurface(basePosition,.3f,new Unity.Mathematics.float3(2,24.08f,0),Game.World.Blocks.BlockId.Turf),"Branch jumped a cliff");
  Check(!Game.Items.TreeItemPlacement.ValidSurface(basePosition,.3f,new Unity.Mathematics.float3(0,20.08f,0),Game.World.Blocks.BlockId.Turf),"Branch overlaps trunk");
  var state=new Game.World.Saving.WorldStateData { Version=10,WorldId="tree",Seed=7,ChunkSizeX=16,ChunkSizeY=256,ChunkSizeZ=16,
   Chunks=System.Array.Empty<Game.World.Saving.ChunkChangesData>(),Equipment=System.Array.Empty<Game.World.Saving.EquipmentSlotData>(),
   TreeItemChunks=new[]{new Game.World.Saving.TreeItemChunkData{X=-1,Z=2},new Game.World.Saving.TreeItemChunkData{X=1,Z=-2}} };
  Check(Valid(state),"New spawn ledger rejected");
  state.TreeItemChunks[1]=state.TreeItemChunks[0];Check(!Valid(state),"Duplicate ledger accepted");
  state.TreeItemChunks=new Game.World.Saving.TreeItemChunkData[]{null};Check(!Valid(state),"Null ledger entry accepted");
  state.TreeItemChunks=null;state.Version=9;Check(Valid(state),"Older world rejected");
  state.Version=10;state.SimulationSeconds=10;
  state.WorldItems=new[]{new Game.World.Saving.WorldItemData{Instance=new Game.Items.ItemInstance{DefinitionId=8,Durability=100,MaxDurability=100},X=-15.5f,Y=20.08f,Z=2.5f,Grounded=true,CollisionRadius=.08f,Gravity=9.81f,LastSimulationSeconds=10}};
  Check(Valid(state),"Saved branch rejected");
  return "PASS actual placement/hash and save validation: deterministic counts, rarity, negative coordinates, dry half-height support, cliffs/trunks/water, v9 compatibility, v10 ledger validation and saved branches.";
 }
}
'@
Add-Type -TypeDefinition ("using Game.World.Generation;`n" + $halfSource + $utility + $test) -ReferencedAssemblies $halfReferences
[TreeItemChecks]::Run()
$database = Read 'Configs/ItemDatabase.asset'
Add-Type -AssemblyName System.Drawing
foreach ($spriteName in 'branch','large_branch') {
 foreach ($suffix in '', '_world') {
  $relative = "Art/UI/Icons/$spriteName$suffix.png"
  $bitmap = [System.Drawing.Bitmap]::new((Join-Path $root $relative))
  try {
   $expectedHeight = if ($suffix -eq '_world') { 16 } else { 32 }
   if ($bitmap.Width -ne 32 -or $bitmap.Height -ne $expectedHeight) { throw "Wrong actual PNG size: $relative" }
   if ($bitmap.GetPixel(0,0).A -ne 0) { throw "Lost alpha: $relative" }
   $opaqueCount=0
   for ($y=0; $y -lt $bitmap.Height; $y++) {
    for ($x=0; $x -lt $bitmap.Width; $x++) { if ($bitmap.GetPixel($x,$y).A -ge 128) { $opaqueCount++ } }
   }
   if ($opaqueCount -lt 8) { throw "Sprite is empty: $relative" }
  } finally { $bitmap.Dispose() }
 }
 $definition = if ($spriteName -eq 'branch') { 'Branch' } else { 'LargeBranch' }
 $asset = if ($definition -eq 'Branch') { Read 'Configs/Items/Branch/Branch.asset' } else { Read "Resources/$definition.asset" }
 $worldGuid = [regex]::Match((Read "Art/UI/Icons/$($spriteName)_world.png.meta"),'guid: ([a-f0-9]+)').Groups[1].Value
 if ($asset -notmatch "WorldSprite: \{fileID: 21300000, guid: $worldGuid," -or $asset -match "Icon: \{fileID: 21300000, guid: $worldGuid,") {
  throw "Icon and world sprite must be separate: $definition"
 }
}
foreach ($name in 'Configs/Items/Branch/Branch','Resources/LargeBranch','Resources/GrassBundle') {
 $asset=Read "$name.asset"
 $guid=[regex]::Match((Read "$name.asset.meta"),'guid: ([a-f0-9]+)').Groups[1].Value
 if ($database -notmatch $guid -or $asset -notmatch 'WorldSprite: \{fileID: 21300000' -or $asset -notmatch 'AllowedSlots: 3') { throw "Unregistered/non-renderable item $name" }
}
foreach ($pattern in 'visited.Contains\(coordinate\)', 'pending.Clear\(\)', 'occupied.Contains\(cell\)', 'tree.PlacedByPlayer', 'visited.Add\(coordinate\)', 'GetBuffer<TreeItemSpawnedChunk>\(owner\).Add', 'break; // At most one', 'WorldItemEntityUtility.Create') {
 if ($spawn -notmatch $pattern) { throw "Missing spawn lifecycle contract: $pattern" }
}
$grass = Read 'Resources/TallGrass.asset'
if ($grass -notmatch 'AllowedSlots: 0' -or $grass -notmatch 'WorldSpriteUpright: 1' -or
    $spawn -notmatch 'surface.Material != BlockId.Turf') { throw 'Tall grass must be rooted on turf.' }
$cut = Read 'Configs/Items/Flint/Skills/CutGrassWorldTarget.asset'
foreach ($pair in @(@('Item','TallGrass'),@('ReplacementItem','GrassBundle'),@('Item','WillowBush'),@('ReplacementItem','WillowRod'))) {
 $guid=[regex]::Match((Read "Resources/$($pair[1]).asset.meta"),'guid: ([a-f0-9]+)').Groups[1].Value
 if ($database -notmatch $guid -or $cut -notmatch " $($pair[0]): .*guid: $guid") { throw "Missing cut target $($pair[1])" }
}
$save=Read 'Scripts/World/Saving/Systems/WorldStateSystem.cs'
if ($save -notmatch 'data.TreeItemChunks' -or $save -notmatch 'TreeItemChunks = CaptureTreeItemChunks\(\)') { throw 'Spawn ledger restore/capture missing' }
'PASS registered item assets and bounded/once-per-chunk spawn + save/restore contracts. Unity sprite import, pickup and visual distribution require Play Mode.'
