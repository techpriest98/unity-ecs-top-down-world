param([string]$MathPath='C:/Program Files/Unity/Hub/Editor/6000.6.7f1/Editor/Data/Managed/UnityEngine/UnityEngine.MathematicsModule.dll')
$ErrorActionPreference='Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
Add-Type -Path $MathPath
$source=Get-Content (Join-Path $root 'Scripts/Items/WorldItemRenderSystem.cs') -Raw
$rect=[regex]::Match($source,'(?s)internal static Vector4 GetSpriteRect\(.*?\n        \}').Value
$depth=[regex]::Match($source,'(?s)internal static float TrimDepthOffset\(.*?;').Value
if(!$rect -or !$depth){throw 'Production trim geometry helpers not found.'}
$code=@'
using System;
using Unity.Mathematics;
using Game.World.Rendering;
SETTINGS
public struct Vector4 {public float x,y,z,w;public Vector4(float a,float b,float c,float d){x=a;y=b;z=c;w=d;}}
public static class SpriteRectChecks{
RECT
DEPTH
 static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
 public static void Run(){
  const float ppu=56f/1.3f; var anchor=new float2(-16.5f,63.75f);
  foreach(bool upright in new[]{false,true})foreach(var crop in new[]{new float2(32,64),new float2(10,58),new float2(12,50),new float2(7,48)}){
   var canvas=new float2(32,64);var offset=(canvas-crop)*.5f;
   var rect=GetSpriteRect(anchor,canvas,crop,offset,upright);
   Check(math.abs(rect.z*ppu-crop.x)<.00001f&&math.abs(rect.w*ppu-crop.y)<.00001f,"Trimmed texels stretched to full canvas");
   float baseLeft=anchor.x-16f/ppu,baseBottom=upright?anchor.y:anchor.y-32f/ppu;
   Check(math.abs(rect.x-(baseLeft+offset.x/ppu))<.00001f&&math.abs(rect.y-(baseBottom+offset.y/ppu))<.00001f,"Lost trim offset/foot registration");
   foreach(float sampleY in new[]{rect.y,rect.y+rect.w*.5f,rect.y+rect.w}){
    float anchorDepth=123.25f;
    float actual=anchorDepth+TrimDepthOffset(rect,anchor.y,!upright)+2f*(sampleY-(rect.y+rect.w*.5f))*(upright?0:1);
    float expected=anchorDepth+(upright?0:2f*(sampleY-anchor.y));
    Check(math.abs(actual-expected)<.0001f,"Cropped ground item left the original Top depth plane");
   }
  }
  var asym=GetSpriteRect(anchor,new float2(32,16),new float2(20,9),new float2(3,6),false);
  Check(math.abs(asym.x-(anchor.x-13f/ppu))<.0001f&&math.abs(asym.y-(anchor.y-2f/ppu))<.0001f,"Asymmetric trim offset lost");
  var rope=GetSpriteRect(anchor,new float2(56,28),new float2(56,28),float2.zero,false,0.7692308f);
  Check(math.abs(rope.z-1f)<.0001f && math.abs(rope.w-.5f)<.0001f && math.abs(rope.x+rope.z*.5f-anchor.x)<.0001f && math.abs(rope.y+rope.w*.5f-anchor.y)<.0001f,"Rope scale or centre changed");
  var full=GetSpriteRect(anchor,new float2(32,16),new float2(32,16),float2.zero,false);
  Check(full.x==anchor.x-16f/ppu&&full.y==anchor.y-8f/ppu&&full.z==32f/ppu&&full.w==16f/ppu&&TrimDepthOffset(full,anchor.y,true)==0,"Untrimmed items regressed");
 }
}
'@
$refs=@((Get-ChildItem (Join-Path $PSHOME 'ref') -Filter '*.dll').FullName)+$MathPath
$settings=Get-Content (Join-Path $root 'Scripts/World/Rendering/BlockAtlasSettings.cs') -Raw
Add-Type -TypeDefinition $code.Replace('SETTINGS',$settings).Replace('RECT',$rect).Replace('DEPTH',$depth) -ReferencedAssemblies $refs
[SpriteRectChecks]::Run()
if(!$source.Contains('sprite.textureRectOffset') -or !$source.Contains('TrimDepthOffset(rect, projected.y')){throw 'Trim geometry/depth not wired into renderer.'}
$atlas=Get-Content (Join-Path $root 'Scripts/Items/WorldItemSpriteAtlas.cs') -Raw
if(!$atlas.Contains('entry.Uv.z * Texture.width - crop.width') -or !$atlas.Contains('entry.Uv.w * Texture.height - crop.height')){throw 'Saved atlas crop-size validation missing.'}
'PASS production sprite geometry: 10x58/12x50/7x48 cropped torches, full/asymmetric trims, 56 PPU with 1.3x item scale, original foot/centre alignment, grounded depth plane, upright depth and stale-atlas guards. Native Unity visual verification pending.'
