param([string]$BuildPath = '../bin/Release/net471')
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms,System.Drawing
$folder = (Resolve-Path (Join-Path $PSScriptRoot $BuildPath)).Path
Add-Type @"
using System;
using System.IO;
using System.Reflection;
public static class LayoutTestDependencies {
 public static void Register(string folder) {
  AppDomain.CurrentDomain.AssemblyResolve += (s,e) => {
   string path = Path.Combine(folder, new AssemblyName(e.Name).Name + ".dll");
   return File.Exists(path) ? Assembly.LoadFrom(path) : null;
  };
 }
}
"@
[LayoutTestDependencies]::Register($folder)
[Reflection.Assembly]::LoadFrom("$folder/BasicTools.dll") | Out-Null
[Reflection.Assembly]::LoadFrom("$folder/HexTools.dll") | Out-Null
[Reflection.Assembly]::LoadFrom("$folder/DBZ LotSS Editor.exe") | Out-Null
[System.Windows.Forms.Application]::EnableVisualStyles()
$control = New-Object DBZ_LotSS_Editor.Data_Battlers
$control.CreateControl()
$control.PerformLayout()
$bitmap = New-Object System.Drawing.Bitmap($control.Width,$control.Height)
$control.DrawToBitmap($bitmap,$control.ClientRectangle)
$bitmap.Save("$PSScriptRoot/battler-layout.png")
# Exercise the real control event handlers against an in-memory fixture.
[HexTools.HexStorage]::Memory = New-Object byte[] 0x100000
[HexTools.HexStorage]::GlobalHexOffset = '0'
[HexTools.MemoryLiterator]::ActionModule = New-Object 'BasicTools.UndoRedoClass[HexTools.MemoryOperationAction]'
$flags = [Reflection.BindingFlags]'Instance,NonPublic,Public'
function Field($name) { $control.GetType().GetField($name,$flags).GetValue($control) }
function Assert($ok,$message) { if (!$ok) { throw $message } }
$control.GetType().GetMethod('UpdateMultiActionControl',$flags).Invoke($control,@())
foreach($name in @('TurnProfileComboBox','ActionSelectorProfileComboBox')) {
 $combo = Field $name
 $before = [Convert]::ToBase64String([HexTools.HexStorage]::Memory)
 $combo.SelectedIndex = 3
 $after = [Convert]::ToBase64String([HexTools.HexStorage]::Memory)
 Assert ($after -ne $before) "$name did not write"
 Assert ([HexTools.MemoryLiterator]::ActionModule.CanUndo) "$name missing history"
 [HexTools.MemoryLiterator]::ActionModule.Undo()
 Assert ([Convert]::ToBase64String([HexTools.HexStorage]::Memory) -eq $before) "$name undo bytes"
 Assert ($combo.SelectedIndex -eq 0) "$name undo control"
 [HexTools.MemoryLiterator]::ActionModule.Redo()
 Assert ([Convert]::ToBase64String([HexTools.HexStorage]::Memory) -eq $after) "$name redo bytes"
 Assert ($combo.SelectedIndex -eq 3) "$name redo control"
 [HexTools.MemoryLiterator]::ActionModule.Undo()
 [HexTools.MemoryLiterator]::ActionModule.Clear()
}
foreach($scale in @(1.0,1.25,1.2)) {
 $control.Scale([Drawing.SizeF]::new($scale,$scale))
 $control.PerformLayout()
 $panels = @($control.Controls.Find('BasicListBoxAssociate1',$true)[0].Controls | Where-Object { $_ -is [HexTools.HexPanel] })
 for($i=0;$i -lt $panels.Count;$i++) {
  for($j=$i+1;$j -lt $panels.Count;$j++) {
   Assert (!$panels[$i].Bounds.IntersectsWith($panels[$j].Bounds)) "Overlapping panels: $($panels[$i].Name), $($panels[$j].Name)"
  }
 }
 foreach($name in @('TurnProfileComboBox','ActionSelectorProfileComboBox','MultiActionSummary','PortraitSpriteIndex')) {
  $child = Field $name
  Assert ($child.Right -le $child.Parent.ClientSize.Width) "$name clipped at scale $scale"
 }
 $skills = Field 'Skills'
 Assert ($skills.Columns[0].Text -eq 'Index' -and $skills.Columns[1].Text -eq 'Skill') 'Missing skill headers'
 Assert (($skills.Columns[0].Width + $skills.Columns[1].Width) -le $skills.ClientSize.Width) 'Skills horizontal overflow'
}
'PASS: profile edits/undo/redo and field containment at 100%, 125%, 150% scaling'
function Dump($c) {
 foreach($child in $c.Controls) {
  if($child.Name -match 'HexPanel|Skills|Profile|Summary|Label|Portrait|Battlers|Flyer') { "$($child.Name): $($child.Bounds) parent=$($c.Name)" }
  Dump $child
 }
}
# Dump $control
$bitmap.Dispose()
$control.Dispose()
