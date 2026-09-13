using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;

namespace DBZ_LotSS_Editor
{
    internal sealed class BattlerSpriteRenderResult
    {
        public Bitmap Bitmap { get; set; }
        public string Summary { get; set; }
        public string Detail { get; set; }
        public string Error { get; set; }
    }

    internal static class BattlerSpriteRenderer
    {
        private const int BattlerLayoutTableOffset = 0x021049;
        private const int BattlerLayoutEntryCount = 45;
        private const int BattlerPaletteTableOffset = 0x0210A3;
        private const int InnerSpriteTableOffset = 0x02113F;
        private const int InnerSpriteTableCount = 33;

        private const int EditorBattlerPointerStreamOffset = 0x0E01D1;
        private const int EditorBattlerPointerStreamMaxEntries = 512;
        private const int EditorBattlerPoseBackWindow = 0x4000;
        private const int EditorBattlerMaxChunkDecompressedSize = 0x3000;
        private const int EditorBattlerPosePreviewMaxColumns = 4;
        private const int RuntimeGroupTableOffset = 0x0A8060; // $15:8060, gfx list pointer + placement list pointer per group.
        private const int RuntimeGroupCount = 0x40;
        private const int RuntimeEditorBattlerGroupCount = 0x21;
        private const int RuntimeGroupStride = 6;

        // The English V1.02 patch places executable code inside Recoome slot 02's
        // compressed block. Recovery is preview-only and enabled solely for the
        // exact damaged block fingerprint; original/edited ROMs are left alone.
        private const string RecoomeDamagedBlockSha256 = "V4EMRF4h6L6c1+YchM8xCj1BRW5nWAa+Vi7waXEsOWY=";
        private static readonly byte[] RecoomeOriginalCompressed = Convert.FromBase64String(
            "AAOSFAD/rwEKAh8/AfkDAfkPTwG0BQw/ff39+/37kAA6enr69L4QBwg4OHhykAEy/0JCgoRA6P6v737/fw6QCFCAAP+Q+ABASK58btsCAIAA/vyBAAAD3wcICBMSkgAHD/iBAhIHBAEPAAd/8N8AgEA/AJAA///Zf4AAMQ2AwAMB////AP/LEBwiMfP/AAD37+/f39/+Nw/w4ODAwMAAvwef+GBHCIAQB/mfAgOcEQP8+3xH/8NAYAADxIeD14CAgAAJA5MBFDT/Ozw/Pz///z/vAcDwPxAHwP7/7z8PP/4QAD8PAPwQCCABMM/wCAwU/yfod1AP9/vz7+NgiK8BEBgXgP2AAAH7+3cIL/P/TELBxfcP8wz/sLy+vnYGAAx+IRkI8AwAg4HRBv8B+zs7MTFx8d/tNBQEDhAAEjL/EgIGBgYCAAT/xOTo6Ojs0oz/FIzMhBjoMHg/4PB48HAg4BUQFvuAEJYdJS87FRp/FAgAHBkXDGEO9qAVAgTwDh4ZFw5eEQHA/w/w0hvAMxzLPwDzAD+QAdEhPuD3/0zz4B0eAKAP3pEPwR8AsEEKwAD+wRAAAINHv3j/fw7xAP9/OIdSJN+AQAAA8Zcl4Hy/P/9/f/wP0gID/HAisBmAgAMAPz//HwM8OwwAL2ff///wh3jBBA9/7fgyBQAP8ADw//D7j3DgFt7x/nD83iAXoS6hr5MXDo/wERgAAdAOUAOBQn8///gHAPB+vdvnetUfB+Adfr1bJ4AA/8YMdMiQYIAAbzz48MDjBQgw8AAOAAH48ODwBg==");

        private static bool HasKnownRecoomeTranslationOverwrite(byte[] rom)
        {
            int offset = 0x081FD7 + GetHeaderOffset(rom);
            if (offset < 0 || offset + RecoomeOriginalCompressed.Length > rom.Length)
                return false;
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(rom, offset, RecoomeOriginalCompressed.Length))
                    == RecoomeDamagedBlockSha256;
        }

        public static BattlerSpriteRenderResult Render(
            byte[] rom,
            int spriteIndex,
            string name,
            string spriteOffsetText,
            string paletteOffsetText,
            int declaredTileCount,
            IReadOnlyList<int> spriteDefinitionOffsets,
            int scale)
        {
            if (rom == null || rom.Length == 0)
            {
                return new BattlerSpriteRenderResult
                {
                    Summary = "No ROM loaded",
                    Detail = "Open a ROM before using this preview."
                };
            }

            scale = Math.Max(1, scale);
            bool hasEditorPalette = TryReadEditorPalette(rom, paletteOffsetText, out int paletteOffset);
            Color[] palette = hasEditorPalette
                ? ReadRomPaletteBGR555(rom, paletteOffset + GetHeaderOffset(rom))
                : CreateGrayscalePalette();

            if (IsSystem2OozaruSprite(spriteIndex, name))
            {
                bool armoredOozaru = spriteIndex == 32
                    || string.Equals(name, "Armored Great Ape", StringComparison.OrdinalIgnoreCase);
                if (TryRenderSystem2OozaruSheet(
                    rom,
                    armoredOozaru,
                    scale,
                    out Bitmap oozaruSheet,
                    out string oozaruDetail))
                {
                    return new BattlerSpriteRenderResult
                    {
                        Bitmap = oozaruSheet,
                        Summary = "System 2 Great Ape previews",
                        Detail = $"{name}: {oozaruDetail}"
                    };
                }

                return new BattlerSpriteRenderResult
                {
                    Summary = "Preview unavailable",
                    Detail = $"{name}: the System 2 Great Ape graphics could not be decoded.",
                    Error = "No renderable System 2 data found."
                };
            }

            if (TryParseNumericValue(spriteOffsetText, out int spriteOffset))
            {
                int nextSpriteOffset = GetNextDistinctEditorSpriteOffset(
                    spriteDefinitionOffsets,
                    spriteOffset,
                    rom.Length - GetHeaderOffset(rom));
                int matchEndOffset = GetEditorSpriteMatchEndOffset(rom, spriteOffset, nextSpriteOffset, declaredTileCount);

                if (TryRenderRuntimeEditorBattlerSheet(
                    rom,
                    spriteIndex,
                    name,
                    spriteOffset,
                    matchEndOffset,
                    palette,
                    scale,
                    out Bitmap runtimeSheet,
                    out string runtimeDetail))
                {
                    return new BattlerSpriteRenderResult
                    {
                        Bitmap = runtimeSheet,
                        Summary = "Runtime battler pose previews",
                        Detail = $"{name}: {runtimeDetail}; palette 0x{paletteOffset:X6}"
                    };
                }

                if (TryRenderRawEditorSheet(
                    rom,
                    spriteOffset,
                    declaredTileCount,
                    palette,
                    scale,
                    out Bitmap rawSheet,
                    out string rawDetail))
                {
                    return new BattlerSpriteRenderResult
                    {
                        Bitmap = rawSheet,
                        Summary = "Packed Battlers-tab source",
                        Detail = $"{name}: no validated runtime pose group matched; showing {rawDetail}; palette 0x{paletteOffset:X6}"
                    };
                }
            }

            return new BattlerSpriteRenderResult
            {
                Summary = "Preview unavailable",
                Detail = $"{name}: no supported battler assembly data was found.",
                Error = "No renderable data found."
            };
        }

        private static bool TryRenderRuntimeEditorBattlerSheet(
            byte[] rom,
            int spriteIndex,
            string name,
            int spriteOffset,
            int nextSpriteOffset,
            Color[] palette,
            int scale,
            out Bitmap bitmap,
            out string detail)
        {
            bitmap = null;
            detail = null;

            bool forcedRuntimeGroup = TryGetForcedRuntimeGroupIndex(spriteIndex, name, spriteOffset, out int forcedGroupIndex);
            RuntimeGroup group;
            int matchCount;
            if (forcedRuntimeGroup)
            {
                if (!TryReadRuntimeGroup(rom, forcedGroupIndex, out group))
                    return false;

                matchCount = 0;
            }
            else if (!TryFindRuntimeGroupForEditorSprite(rom, spriteOffset, nextSpriteOffset, out group, out matchCount))
            {
                return false;
            }

            var poses = new List<RuntimePosePreview>();
            var incompletePoseIndexes = new List<int>();
            var duplicatePoseIndexes = new List<int>();
            var posesByHash = new Dictionary<string, RuntimePosePreview>();
            try
            {
                int headerOffset = GetHeaderOffset(rom);
                int poseSlotCount = GetRuntimePoseSlotCount(rom, group);
                for (int poseIndex = 0; poseIndex < poseSlotCount; poseIndex++)
                {
                    int gfxPointerOffset = group.GfxListPcOffset + headerOffset + poseIndex * 3;
                    if (!TryReadPointer24(rom, gfxPointerOffset, out int gfxBank, out int gfxAddress))
                        continue;

                    if (!forcedRuntimeGroup)
                    {
                        int poseMatchCount = CountRuntimeGfxChainCompressedOffsetsInRange(rom, gfxBank, gfxAddress, spriteOffset, nextSpriteOffset);
                        if (poseMatchCount == 0)
                            continue;
                    }

                    if (!TryDecodeRuntimeGfxChain(rom, gfxBank, gfxAddress, out byte[] tileData, out int tileCount))
                        continue;

                    int placementPoseIndex = ResolveRuntimePlacementPoseIndex(rom, group, poseIndex);
                    int placementPointerOffset = group.PlacementListPcOffset + headerOffset + placementPoseIndex * 2;
                    if (!TryReadU16(rom, placementPointerOffset, out int placementAddress) || placementAddress < 0x8000)
                        continue;

                    List<RuntimePlacementRecord> placements = ParseRuntimePlacementRecords(rom, group.PlacementBank, placementAddress, out int placementHeader);
                    if (placementPoseIndex == poseIndex && TryResolveRuntimeGraphicsPart(
                        rom, group, poseIndex, tileCount, out List<RuntimePlacementRecord> partPlacements,
                        out int parentPoseIndex))
                    {
                        // Finding this blob in another frame does not establish
                        // a complete pose for this slot. $85:C029 loads a direct
                        // blob alone, not as a delta over that other frame.
                        // Never borrow its placements and call the fragment a pose.
                        continue;
                    }
                    if (!IsValidRuntimePosePlacement(placements))
                        continue;

                    if (!HasCompleteRuntimePoseTileCoverage(
                        tileCount,
                        placements,
                        placementHeader,
                        group.TileBase,
                        group.EmitAttrXor))
                    {
                        incompletePoseIndexes.Add(poseIndex);
                        continue;
                    }

                    Bitmap pose = RenderRuntimeOamPose(
                        tileData,
                        placements,
                        placementHeader,
                        group.TileBase,
                        group.EmitAttrXor,
                        palette,
                        scale);
                    if (pose == null)
                        continue;

                    string poseHash = GetBitmapSignature(pose);
                    if (posesByHash.TryGetValue(poseHash, out RuntimePosePreview sharedPose))
                    {
                        duplicatePoseIndexes.Add(poseIndex);
                        sharedPose.AliasIndexes.Add(poseIndex);
                        pose.Dispose();
                        continue;
                    }

                    var preview = new RuntimePosePreview
                    {
                        Index = poseIndex,
                        Bitmap = pose,
                        RecordCount = placements.Count,
                        TileCount = tileCount
                    };
                    poses.Add(preview);
                    posesByHash.Add(poseHash, preview);
                }

                if (poses.Count == 0)
                    return false;

                bitmap = RenderRuntimePoseContactSheet(poses, palette[0]);
                string baseDetail = forcedRuntimeGroup
                    ? $"{poses.Count} unique runtime previews from group 0x{group.Index:X2}, source 0x{spriteOffset:X6}"
                    : $"{poses.Count} unique runtime previews from group 0x{group.Index:X2} ({matchCount} matching graphics chunks, source 0x{spriteOffset:X6})";
                detail = BuildRuntimePoseDetail(baseDetail, incompletePoseIndexes, duplicatePoseIndexes);
                if (group.Index == 0x13 && HasKnownRecoomeTranslationOverwrite(rom))
                    detail += "; slot 02 recovered from original graphics (known English-patch overwrite)";
                return bitmap != null;
            }
            finally
            {
                foreach (RuntimePosePreview pose in poses)
                    pose.Bitmap?.Dispose();
            }
        }

        private static bool TryFindRuntimeGroupForEditorSprite(
            byte[] rom,
            int spriteOffset,
            int nextSpriteOffset,
            out RuntimeGroup group,
            out int matchCount)
        {
            group = null;
            matchCount = 0;

            for (int groupIndex = 0; groupIndex < RuntimeGroupCount; groupIndex++)
            {
                if (!TryReadRuntimeGroup(rom, groupIndex, out RuntimeGroup candidate))
                    continue;

                int count = CountRuntimeGroupGraphicsInRange(rom, candidate, spriteOffset, nextSpriteOffset);
                if (count > matchCount)
                {
                    matchCount = count;
                    group = candidate;
                }
            }

            return group != null && matchCount > 0;
        }

        private static string FormatPoseIndexList(IEnumerable<int> poseIndexes)
        {
            return string.Join(", ", poseIndexes.Select(index => index.ToString("D2", CultureInfo.InvariantCulture)));
        }

        private static string BuildRuntimePoseDetail(
            string baseDetail,
            List<int> incompletePoseIndexes,
            List<int> duplicatePoseIndexes)
        {
            var details = new List<string> { baseDetail };
            if (incompletePoseIndexes.Count > 0)
                details.Add($"incomplete runtime slots {FormatPoseIndexList(incompletePoseIndexes)}");
            if (duplicatePoseIndexes.Count > 0)
                details.Add($"shared slots {FormatPoseIndexList(duplicatePoseIndexes)} are grouped with their matching pose (slot numbers retained in labels)");

            return string.Join("; ", details);
        }

        private static bool TryGetForcedRuntimeGroupIndex(int spriteIndex, string name, int spriteOffset, out int groupIndex)
        {
            groupIndex = -1;

            if (spriteIndex >= 0 && spriteIndex < RuntimeEditorBattlerGroupCount)
            {
                groupIndex = spriteIndex;
                return true;
            }

            return false;
        }

        private static int ResolveRuntimePlacementPoseIndex(byte[] rom, RuntimeGroup group, int poseIndex)
        {
            // Some original-ROM slots are placeholders: their graphics pointer
            // aliases a normal pose, while their layout still names another pose.
            // Resolve by actual pointer identity, not character-name exceptions.
            if (poseIndex == 1 && RuntimeGraphicsPointersEqual(rom, group, 1, 2))
                return 2;

            if (group.Index < 0x1C && poseIndex >= 19)
            {
                foreach (int canonical in new[] { 0, 5, 6 })
                {
                    if (RuntimeGraphicsPointersEqual(rom, group, poseIndex, canonical))
                        return canonical;
                }
            }
            return poseIndex;
        }

        private static bool RuntimeGraphicsPointersEqual(byte[] rom, RuntimeGroup group, int first, int second)
        {
            int offset = group.GfxListPcOffset + GetHeaderOffset(rom);
            int a = offset + first * 3;
            int b = offset + second * 3;
            return a >= 0 && b >= 0 && a + 2 < rom.Length && b + 2 < rom.Length
                && rom[a] == rom[b] && rom[a + 1] == rom[b + 1] && rom[a + 2] == rom[b + 2];
        }

        private static bool TryResolveRuntimeGraphicsPart(
            byte[] rom, RuntimeGroup group, int poseIndex, int tileCount,
            out List<RuntimePlacementRecord> placements, out int parentPoseIndex)
        {
            placements = null;
            parentPoseIndex = -1;
            // Diagnostic identification only: slot 01 sometimes names a shared
            // block used inside another frame. This does NOT recover slot 01's
            // intended complete pose. The caller must not render these borrowed
            // placements as a substitute for that slot's own layout.
            if (poseIndex != 1 || group.Index >= 0x1C)
                return false;
            int header = GetHeaderOffset(rom);
            // The affected stock entries have neither a separate pose layout nor
            // a complete graphics bank: layout 01 aliases layout 00 or 02 and the
            // graphics are a component inside another frame. Do not classify an
            // edited/new independent layout this way just because it shares tiles.
            int layoutTable = group.PlacementListPcOffset + header;
            if (!TryReadU16(rom, layoutTable + 2, out int ownLayout)
                || !TryReadU16(rom, layoutTable, out int firstLayout)
                || !TryReadU16(rom, layoutTable + 4, out int secondLayout)
                || (ownLayout != firstLayout && ownLayout != secondLayout))
                return false;
            if (!TryReadPointer24(rom, group.GfxListPcOffset + header + poseIndex * 3,
                    out int partBank, out int partAddress)
                || !TryLoRomPointerToPcOffset(partBank, partAddress, out int partPc)
                || !TryReadU16(rom, partPc + header, out int size) || size >= 0x8000)
                return false;

            int count = GetRuntimePoseSlotCount(rom, group);
            for (int parent = 0; parent < count; parent++)
            {
                if (parent == poseIndex
                    || !TryReadPointer24(rom, group.GfxListPcOffset + header + parent * 3,
                        out int bank, out int address))
                    continue;
                int tileStart = 0;
                foreach (int chunkPc in GetRuntimeGfxChainCompressedOffsets(rom, bank, address))
                {
                    if (!TryReadU16(rom, chunkPc + header, out int chunkSize))
                        break;
                    if (chunkPc == partPc && bank == partBank)
                    {
                        int layoutIndex = ResolveRuntimePlacementPoseIndex(rom, group, parent);
                        if (!TryReadU16(rom, group.PlacementListPcOffset + header + layoutIndex * 2,
                                out int layoutAddress))
                            break;
                        List<RuntimePlacementRecord> parentRecords = ParseRuntimePlacementRecords(
                            rom, group.PlacementBank, layoutAddress, out int parentHeader);
                        if (parentHeader != 0 || !IsValidRuntimePosePlacement(parentRecords))
                            break;
                        var part = new List<RuntimePlacementRecord>();
                        foreach (RuntimePlacementRecord record in parentRecords)
                        {
                            int localTile = (record.Tile | ((record.Attr & 1) << 8)) - tileStart;
                            if (localTile < 0 || localTile >= tileCount)
                                continue;
                            part.Add(new RuntimePlacementRecord
                            {
                                X = record.X, Y = record.Y, RawX = record.RawX, RawY = record.RawY,
                                Tile = localTile & 0xFF,
                                Attr = (record.Attr & 0xFE) | ((localTile >> 8) & 1)
                            });
                        }
                        if (part.Count > 0)
                        {
                            placements = part;
                            parentPoseIndex = parent;
                            return true;
                        }
                    }
                    tileStart += chunkSize / 32;
                }
            }
            return false;
        }

        private static int CountRuntimeGroupGraphicsInRange(byte[] rom, RuntimeGroup group, int spriteOffset, int nextSpriteOffset)
        {
            int count = 0;
            int headerOffset = GetHeaderOffset(rom);

            int poseSlotCount = GetRuntimePoseSlotCount(rom, group);
            for (int poseIndex = 0; poseIndex < poseSlotCount; poseIndex++)
            {
                int gfxPointerOffset = group.GfxListPcOffset + headerOffset + poseIndex * 3;
                if (!TryReadPointer24(rom, gfxPointerOffset, out int gfxBank, out int gfxAddress))
                    continue;

                foreach (int pcOffset in GetRuntimeGfxChainCompressedOffsets(rom, gfxBank, gfxAddress))
                {
                    if (pcOffset >= spriteOffset && pcOffset < nextSpriteOffset)
                        count++;
                }
            }

            return count;
        }

        private static int CountRuntimeGfxChainCompressedOffsetsInRange(byte[] rom, int bank, int address, int spriteOffset, int nextSpriteOffset)
        {
            int count = 0;
            foreach (int pcOffset in GetRuntimeGfxChainCompressedOffsets(rom, bank, address))
            {
                if (pcOffset >= spriteOffset && pcOffset < nextSpriteOffset)
                    count++;
            }

            return count;
        }

        private static bool IsValidRuntimePosePlacement(List<RuntimePlacementRecord> placements)
        {
            return placements.Count > 0;
        }

        private static bool HasCompleteRuntimePoseTileCoverage(
            int tileCount,
            List<RuntimePlacementRecord> placements,
            int placementHeader,
            int tileBase,
            int emitAttrXor)
        {
            if (tileCount <= 0 || placements.Count == 0)
                return false;

            bool large = (placementHeader & 1) != 0;
            foreach (RuntimePlacementRecord placement in placements)
            {
                int attr = (placement.Attr ^ emitAttrXor) & 0xFF;
                int oamTile = placement.Tile | ((attr & 1) << 8);
                int localTile = oamTile - tileBase;

                if (large)
                {
                    if (localTile < 0 ||
                        localTile + 1 >= tileCount ||
                        localTile + 16 >= tileCount ||
                        localTile + 17 >= tileCount)
                    {
                        return false;
                    }
                }
                else if (localTile < 0 || localTile >= tileCount)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool TryReadRuntimeGroup(byte[] rom, int groupIndex, out RuntimeGroup group)
        {
            group = null;
            int headerOffset = GetHeaderOffset(rom);
            int entryOffset = RuntimeGroupTableOffset + headerOffset + groupIndex * RuntimeGroupStride;
            if (entryOffset < 0 || entryOffset + 5 >= rom.Length)
                return false;

            if (!TryReadPointer24(rom, entryOffset, out int gfxBank, out int gfxAddress) ||
                !TryLoRomPointerToPcOffset(gfxBank, gfxAddress, out int gfxListPcOffset))
                return false;

            if (!TryReadPointer24(rom, entryOffset + 3, out int placementBank, out int placementAddress) ||
                !TryLoRomPointerToPcOffset(placementBank, placementAddress, out int placementListPcOffset))
                return false;

            group = new RuntimeGroup
            {
                Index = groupIndex,
                GfxBank = gfxBank,
                GfxAddress = gfxAddress,
                GfxListPcOffset = gfxListPcOffset,
                PlacementBank = placementBank,
                PlacementAddress = placementAddress,
                PlacementListPcOffset = placementListPcOffset,
                TileBase = 0,
                EmitAttrXor = 0
            };
            return true;
        }

        private static int GetRuntimePoseSlotCount(byte[] rom, RuntimeGroup group)
        {
            // Each placement pointer list is immediately followed by its streams.
            // The first pointer need not reference the first stream: use the lowest
            // target while walking the list, stopping before that target. A fixed
            // 32-slot scan crosses into stream data for Frieza III (28 slots), and
            // truncates longer lists such as Goku (40) and Vegeta (37).
            int tableAddress = group.PlacementAddress;
            int endAddress = Math.Min(0x10000, tableAddress + 64 * 2);
            int fileOffset = group.PlacementListPcOffset + GetHeaderOffset(rom);
            for (int index = 0; tableAddress + index * 2 < endAddress; index++)
            {
                if (!TryReadU16(rom, fileOffset + index * 2, out int target)
                    || target < tableAddress + (index + 1) * 2)
                    return 0;
                endAddress = Math.Min(endAddress, target);
            }
            int length = endAddress - tableAddress;
            if ((length & 1) != 0)
                return 0;
            int count = length / 2;
            // Shared placement lists can be longer than the character's graphics
            // list (Nail borrows Piccolo's list). Do not enter the next gfx list.
            for (int index = 0; index < RuntimeEditorBattlerGroupCount; index++)
            {
                if (TryReadRuntimeGroup(rom, index, out RuntimeGroup other)
                    && other.GfxBank == group.GfxBank && other.GfxAddress > group.GfxAddress)
                {
                    int distance = other.GfxAddress - group.GfxAddress;
                    if (distance % 3 == 0)
                        count = Math.Min(count, distance / 3);
                }
            }
            return count;
        }

        private static IEnumerable<int> GetRuntimeGfxChainCompressedOffsets(byte[] rom, int bank, int address)
        {
            if (!TryLoRomPointerToPcOffset(bank, address, out int pcOffset))
                yield break;

            int fileOffset = pcOffset + GetHeaderOffset(rom);
            if (!TryReadU16(rom, fileOffset, out int first) || first == 0)
                yield break;

            if (first < 0x8000)
            {
                if (CanDecodeRuntimeGfxBlob(rom, bank, address, out int blobPcOffset))
                    yield return blobPcOffset;
                yield break;
            }

            int cursor = fileOffset;
            for (int i = 0; i < 64; i++)
            {
                if (!TryReadU16(rom, cursor, out int chunkAddress) || chunkAddress < 0x8000)
                    yield break;

                if (CanDecodeRuntimeGfxBlob(rom, bank, chunkAddress, out int blobPcOffset))
                    yield return blobPcOffset;

                cursor += 2;
            }
        }

        private static bool TryDecodeRuntimeGfxChain(byte[] rom, int bank, int address, out byte[] tileData, out int tileCount)
        {
            tileData = null;
            tileCount = 0;

            if (!TryLoRomPointerToPcOffset(bank, address, out int pcOffset))
                return false;

            int fileOffset = pcOffset + GetHeaderOffset(rom);
            if (!TryReadU16(rom, fileOffset, out int first) || first == 0)
                return false;

            var chunks = new List<byte[]>();
            if (first < 0x8000)
            {
                if (!TryDecodeRuntimeGfxBlob(rom, bank, address, out byte[] chunk))
                    return false;

                chunks.Add(chunk);
            }
            else
            {
                int cursor = fileOffset;
                for (int i = 0; i < 64; i++)
                {
                    if (!TryReadU16(rom, cursor, out int chunkAddress) || chunkAddress < 0x8000)
                        break;

                    if (TryDecodeRuntimeGfxBlob(rom, bank, chunkAddress, out byte[] chunk))
                        chunks.Add(chunk);

                    cursor += 2;
                }
            }

            if (chunks.Count == 0)
                return false;

            tileData = chunks.SelectMany(chunk => chunk).ToArray();
            tileCount = tileData.Length / 32;
            return tileCount > 0;
        }

        private static bool CanDecodeRuntimeGfxBlob(byte[] rom, int bank, int address, out int pcOffset)
        {
            pcOffset = 0;
            if (!TryLoRomPointerToPcOffset(bank, address, out pcOffset))
                return false;

            int fileOffset = pcOffset + GetHeaderOffset(rom);
            if (!TryReadU16(rom, fileOffset, out int expectedSize) ||
                expectedSize <= 0 ||
                expectedSize > 0x20000 ||
                (expectedSize % 32) != 0)
                return false;

            byte[] raw = DecompressPortraitLzss(rom, fileOffset);
            return raw != null && raw.Length == expectedSize && raw.Length >= 32;
        }

        private static bool TryDecodeRuntimeGfxBlob(byte[] rom, int bank, int address, out byte[] tileData)
        {
            tileData = null;
            if (!CanDecodeRuntimeGfxBlob(rom, bank, address, out int pcOffset))
                return false;

            byte[] raw = pcOffset == 0x081FD7 && HasKnownRecoomeTranslationOverwrite(rom)
                ? DecompressPortraitLzss(RecoomeOriginalCompressed, 0)
                : DecompressPortraitLzss(rom, pcOffset + GetHeaderOffset(rom));
            if (raw == null || raw.Length < 32 || (raw.Length % 32) != 0)
                return false;

            tileData = ApplyBitplaneInterleave(raw);
            return true;
        }

        private static List<RuntimePlacementRecord> ParseRuntimePlacementRecords(byte[] rom, int bank, int address, out int placementHeader)
        {
            placementHeader = 0;
            var records = new List<RuntimePlacementRecord>();

            if (!TryLoRomPointerToPcOffset(bank, address, out int pcOffset))
                return records;

            int offset = pcOffset + GetHeaderOffset(rom);
            if (offset < 0 || offset >= rom.Length)
                return records;

            // The table points at the compact stream consumed by $85:BF70,
            // before it expands to the final y,tile,attr,x stream emitted by
            // $85:9626. $82 is a descending-tile run, $81/$84 switch default
            // attrs, and $83 makes the next attr explicit in each record.
            int defaultAttr = 0x30;

            for (int safety = 0; safety < 0x100 && offset < rom.Length; safety++)
            {
                int command = rom[offset];
                if (command == 0x80)
                    break;

                if (command == 0x81)
                {
                    defaultAttr = 0x70;
                    offset++;
                    continue;
                }

                if (command == 0x83)
                {
                    defaultAttr = 0xFF;
                    offset++;
                    continue;
                }

                if (command == 0x84)
                {
                    defaultAttr = 0x30;
                    offset++;
                    continue;
                }

                if (command == 0x82)
                {
                    offset++;
                    if (offset >= rom.Length)
                        break;

                    int count = rom[offset++];
                    for (int tile = count; tile >= 0 && offset < rom.Length; tile--)
                    {
                        int rawY = rom[offset++];
                        int attr = defaultAttr;
                        if (defaultAttr == 0xFF)
                        {
                            if (offset >= rom.Length)
                                return records;
                            attr = rom[offset++];
                        }

                        if (offset >= rom.Length)
                            return records;

                        int rawX = rom[offset++];
                        records.Add(new RuntimePlacementRecord
                        {
                            X = SignedByte(rawX),
                            Y = SignedByte(rawY),
                            Tile = tile & 0xFF,
                            Attr = attr,
                            RawX = rawX,
                            RawY = rawY
                        });
                    }

                    continue;
                }

                int rawLiteralY = command;
                offset++;
                if (offset >= rom.Length)
                    break;

                int tileOrCounter = rom[offset++];
                int literalAttr = defaultAttr;
                if (defaultAttr == 0xFF)
                {
                    if (offset >= rom.Length)
                        break;

                    literalAttr = rom[offset++];
                }

                if (offset >= rom.Length)
                    break;

                int rawLiteralX = rom[offset++];
                records.Add(new RuntimePlacementRecord
                {
                    X = SignedByte(rawLiteralX),
                    Y = SignedByte(rawLiteralY),
                    Tile = tileOrCounter,
                    Attr = literalAttr,
                    RawX = rawLiteralX,
                    RawY = rawLiteralY
                });
            }

            return records;
        }

        private static Bitmap RenderRuntimeOamPose(
            byte[] tileData,
            List<RuntimePlacementRecord> placements,
            int placementHeader,
            int tileBase,
            int emitAttrXor,
            Color[] palette,
            int scale)
        {
            bool large = (placementHeader & 1) != 0;
            var sprites = new List<RuntimeSpriteImage>();

            try
            {
                foreach (RuntimePlacementRecord placement in placements)
                {
                    int x = placement.X;
                    int y = placement.Y;
                    if ((emitAttrXor & 0x40) != 0)
                        x = SignedByte((0xF8 - placement.RawX) & 0xFF);
                    if ((emitAttrXor & 0x80) != 0)
                        y = SignedByte((0xF8 - placement.RawY) & 0xFF);

                    int attr = (placement.Attr ^ emitAttrXor) & 0xFF;
                    int oamTile = placement.Tile | ((attr & 1) << 8);
                    int localTile = oamTile - tileBase;
                    bool hflip = (attr & 0x40) != 0;
                    bool vflip = (attr & 0x80) != 0;

                    Bitmap sprite = RenderRuntimeOamSprite(tileData, localTile, large, hflip, vflip, palette);
                    if (sprite == null)
                        continue;

                    sprites.Add(new RuntimeSpriteImage
                    {
                        X = x,
                        Y = y,
                        Bitmap = sprite
                    });
                }

                if (sprites.Count == 0)
                    return null;

                int minX = sprites.Min(sprite => sprite.X);
                int minY = sprites.Min(sprite => sprite.Y);
                int maxX = sprites.Max(sprite => sprite.X + sprite.Bitmap.Width);
                int maxY = sprites.Max(sprite => sprite.Y + sprite.Bitmap.Height);
                const int margin = 8;

                var native = new Bitmap(
                    Math.Max(1, maxX - minX + margin * 2),
                    Math.Max(1, maxY - minY + margin * 2),
                    PixelFormat.Format32bppArgb);

                using (Graphics graphics = Graphics.FromImage(native))
                {
                    graphics.Clear(Color.Transparent);
                    foreach (RuntimeSpriteImage sprite in sprites)
                        graphics.DrawImageUnscaled(sprite.Bitmap, sprite.X - minX + margin, sprite.Y - minY + margin);
                }

                return ScaleBitmapNearest(native, scale);
            }
            finally
            {
                foreach (RuntimeSpriteImage sprite in sprites)
                    sprite.Bitmap?.Dispose();
            }
        }

        private static Bitmap RenderRuntimeOamSprite(
            byte[] tileData,
            int tileIndex,
            bool large,
            bool hflip,
            bool vflip,
            Color[] palette)
        {
            Bitmap sprite = new Bitmap(large ? 16 : 8, large ? 16 : 8, PixelFormat.Format32bppArgb);
            bool drewAnyTile = false;

            if (large)
            {
                drewAnyTile |= DrawTileNative(sprite, tileData, tileIndex, palette, 0, 0, true);
                drewAnyTile |= DrawTileNative(sprite, tileData, tileIndex + 1, palette, 8, 0, true);
                drewAnyTile |= DrawTileNative(sprite, tileData, tileIndex + 16, palette, 0, 8, true);
                drewAnyTile |= DrawTileNative(sprite, tileData, tileIndex + 17, palette, 8, 8, true);
            }
            else
            {
                drewAnyTile = DrawTileNative(sprite, tileData, tileIndex, palette, 0, 0, true);
            }

            if (!drewAnyTile)
            {
                sprite.Dispose();
                return null;
            }

            if (hflip && vflip)
                sprite.RotateFlip(RotateFlipType.RotateNoneFlipXY);
            else if (hflip)
                sprite.RotateFlip(RotateFlipType.RotateNoneFlipX);
            else if (vflip)
                sprite.RotateFlip(RotateFlipType.RotateNoneFlipY);

            return sprite;
        }

        private static bool DrawTileNative(Bitmap bitmap, byte[] tileData, int tileIndex, Color[] palette, int x, int y, bool transparentZero)
        {
            int tileOffset = tileIndex * 32;
            if (tileIndex < 0 || tileOffset < 0 || tileOffset + 32 > tileData.Length)
                return false;

            bool drew = false;
            for (int row = 0; row < 8; row++)
            {
                byte bp0 = tileData[tileOffset + row * 2];
                byte bp1 = tileData[tileOffset + row * 2 + 1];
                byte bp2 = tileData[tileOffset + 16 + row * 2];
                byte bp3 = tileData[tileOffset + 16 + row * 2 + 1];

                for (int col = 0; col < 8; col++)
                {
                    int shift = 7 - col;
                    int pixel = ((bp0 >> shift) & 1)
                              | (((bp1 >> shift) & 1) << 1)
                              | (((bp2 >> shift) & 1) << 2)
                              | (((bp3 >> shift) & 1) << 3);

                    if (transparentZero && pixel == 0)
                        continue;

                    bitmap.SetPixel(x + col, y + row, palette[Math.Min(pixel, palette.Length - 1)]);
                    drew = true;
                }
            }

            return drew;
        }

        private static string GetBitmapSignature(Bitmap bitmap)
        {
            unchecked
            {
                int hashA = 17;
                int hashB = 23;
                for (int y = 0; y < bitmap.Height; y++)
                {
                    for (int x = 0; x < bitmap.Width; x++)
                    {
                        int argb = bitmap.GetPixel(x, y).ToArgb();
                        hashA = hashA * 31 + argb;
                        hashB = hashB * 131 + argb;
                    }
                }

                return string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}x{1}:{2:X8}:{3:X8}",
                    bitmap.Width,
                    bitmap.Height,
                    hashA,
                    hashB);
            }
        }

        private static Bitmap RenderRuntimePoseContactSheet(List<RuntimePosePreview> poses, Color backgroundColor)
        {
            string[] labels = poses.Select(pose => $"pose {pose.Index:D2}"
                + (pose.AliasIndexes.Count == 0 ? string.Empty
                    : $" (also {FormatPoseIndexList(pose.AliasIndexes)})")).ToArray();
            int maxWidth = poses.Max(pose => pose.Bitmap.Width);
            int maxHeight = poses.Max(pose => pose.Bitmap.Height);
            const int labelHeight = 18;
            const int padding = 8;
            int columns = Math.Min(4, Math.Max(1, poses.Count));
            int rows = (poses.Count + columns - 1) / columns;
            int cellWidth = maxWidth + padding * 2;
            int cellHeight = maxHeight + labelHeight + padding * 2;
            using (var measurement = new Bitmap(1, 1))
            using (Graphics graphics = Graphics.FromImage(measurement))
            using (var font = new Font("Segoe UI", 8f))
            {
                cellWidth = Math.Max(cellWidth,
                    (int)Math.Ceiling(labels.Max(label => graphics.MeasureString(label, font).Width)) + padding * 2);
            }

            Bitmap sheet = new Bitmap(columns * cellWidth, rows * cellHeight, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(sheet))
            using (Brush textBrush = new SolidBrush(Color.White))
            using (Brush labelBackBrush = new SolidBrush(Color.FromArgb(180, 0, 0, 0)))
            using (Font font = new Font("Segoe UI", 8f))
            {
                graphics.Clear(backgroundColor);
                graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                graphics.PixelOffsetMode = PixelOffsetMode.Half;

                for (int i = 0; i < poses.Count; i++)
                {
                    RuntimePosePreview pose = poses[i];
                    int column = i % columns;
                    int row = i / columns;
                    int x = column * cellWidth;
                    int y = row * cellHeight;
                    string label = labels[i];
                    SizeF labelSize = graphics.MeasureString(label, font);
                    graphics.FillRectangle(labelBackBrush, x + 2, y + 2, labelSize.Width + 4, labelSize.Height + 2);
                    graphics.DrawString(label, font, textBrush, x + 4, y + 3);
                    graphics.DrawImageUnscaled(
                        pose.Bitmap,
                        x + (cellWidth - pose.Bitmap.Width) / 2,
                        y + labelHeight + (cellHeight - labelHeight - pose.Bitmap.Height) / 2);
                }
            }

            return sheet;
        }

        private static bool IsSystem2OozaruSprite(int spriteIndex, string name)
        {
            return spriteIndex == 31
                || spriteIndex == 32
                || string.Equals(name, "Great Ape", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "Armored Great Ape", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryRenderSystem2OozaruSheet(
            byte[] rom,
            bool armored,
            int scale,
            out Bitmap bitmap,
            out string detail)
        {
            bitmap = null;
            detail = null;
            int header = GetHeaderOffset(rom);
            var headTiles = new byte[2][];
            int[] headSources = { 0x07D730, 0x07DEED };
            for (int i = 0; i < headSources.Length; i++)
            {
                byte[] raw = DecompressPortraitLzss(rom, headSources[i] + header);
                if (raw == null || raw.Length == 0 || raw.Length % 32 != 0)
                    return false;
                headTiles[i] = ApplyBitplaneInterleave(raw);
            }

            // $85:FDB9/$85:FE0D select four BG graphics actions and maps:
            // 91/92 are Vegeta's torso/arm; 93/94 are the unarmored torso/arm.
            // $85:E089 resolves actions through $1D:92B2 and $05:E0B1.
            // These are 2bpp BG tiles, NOT the 4bpp OBJ head graphics.
            int bodyVariant = armored ? 0 : 2;
            using (Bitmap body = DecodeOozaruBackground(rom, bodyVariant))
            using (Bitmap arm = DecodeOozaruBackground(rom, bodyVariant + 1))
            {
                if (body == null || arm == null)
                    return false;

                Color[] headPalette = ReadRomPaletteBGR555(rom, 0x0BC159 + header);
                var previews = new List<System2PosePreview>();
                try
                {
                    // $85:FEAF emits A8 + head state. $9D:878A resolves those
                    // states to $17:BA09 profiles 28..2C. These are five HEAD
                    // frames, not five complete battle animations.
                    for (int state = 0; state < 5; state++)
                    {
                        List<RuntimePlacementRecord> placements =
                            ParseSideLanePlacementRecords(rom, 0x28 + state, out int placementHeader);
                        if (placements.Count == 0)
                            return false;

                        using (var canvas = new Bitmap(256, 224, PixelFormat.Format32bppArgb))
                        {
                            using (Graphics graphics = Graphics.FromImage(canvas))
                            {
                                // Runtime anchor from $85:FEAF: x=$74, y=$40.
                                // Body and OBJ group share their stored orientation.
                                DrawOozaruLayer(graphics, headTiles[state < 3 ? 0 : 1],
                                    placements, placementHeader, headPalette, 0x74, 0x40);
                                // Both torso maps use high-priority BG tiles (bit
                                // $2000); $85:FEAF emits the head at OBJ priority 0.
                                // The shoulder therefore occludes the lower head.
                                graphics.DrawImageUnscaled(body, 0, 0);
                            }
                            previews.Add(new System2PosePreview
                            {
                                Name = $"head pose {state + 1}",
                                Bitmap = CropAndScaleOozaru(canvas, scale)
                            });
                        }
                    }

                    // The extended arm is an independently positioned background
                    // layer. Show the decoded part, without inventing a head/body
                    // animation state or claiming the animation set is complete.
                    previews.Add(new System2PosePreview
                    {
                        Name = "punch arm (layer)",
                        Bitmap = CropAndScaleOozaru(arm, scale)
                    });
                    if (previews.Any(preview => preview.Bitmap == null))
                        return false;

                    bitmap = RenderSystem2PoseContactSheet(previews, Color.FromArgb(220, 240, 240));
                    detail = $"5 head frames on ROM-decoded {(armored ? "Vegeta armored" : "unarmored")} torso + punch-arm layer; "
                        + "2bpp BG maps $17:BC85, 4bpp OBJ profiles $28-$2C; animation timing/positions not enumerated";
                    return bitmap != null;
                }
                finally
                {
                    foreach (System2PosePreview preview in previews)
                        preview.Bitmap?.Dispose();
                }
            }
        }

        private static Bitmap CropAndScaleOozaru(Bitmap source, int scale)
        {
            Bitmap cropped = CropTransparentBitmap(source, 8);
            if (cropped == null || scale == 1)
                return cropped;
            return ScaleBitmapNearest(cropped, scale);
        }

        private static Bitmap DecodeOozaruBackground(byte[] rom, int variant)
        {
            if (variant < 0 || variant > 3)
                return null;

            int header = GetHeaderOffset(rom);
            int actionIndex = 0x0E92B2 + header + 0x91 + variant;
            if (actionIndex >= rom.Length)
                return null;
            int graphicsPointer = 0x02E0B1 + header + rom[actionIndex] * 3;
            if (!TryReadPointer24(rom, graphicsPointer, out int bank, out int address)
                || !TryLoRomPointerToPcOffset(bank, address, out int graphicsOffset)
                || !TryReadU16(rom, 0x0BBC85 + header + variant * 2, out int mapAddress)
                || mapAddress < 0x8000)
                return null;

            byte[] raw = DecompressPortraitLzss(rom, graphicsOffset + header);
            if (raw == null || raw.Length == 0 || raw.Length % 16 != 0)
                return null;
            byte[] tiles = ApplyBitplaneInterleave(raw);
            // $85:FDB9 copies 64 palette bytes from $08:ED80 or $08:EDC0:
            // eight 4-color BG subpalettes, independently selected per tile.
            int paletteOffset = 0x046D80 + header + (variant >= 2 ? 64 : 0);
            Color[] palette = ReadRomPaletteBGR555(rom, paletteOffset)
                .Concat(ReadRomPaletteBGR555(rom, paletteOffset + 32)).ToArray();
            int cursor = 0x0B0000 + mapAddress + header;
            var canvas = new Bitmap(256, 224, PixelFormat.Format32bppArgb);
            bool complete = false;
            try
            {
                if (!TryReadU16(rom, cursor, out int position))
                    return null;
                cursor += 2;
                // $85:EAA4: destination byte offset followed by tile words;
                // FFFE starts another row/run, FFFF ends the map.
                for (int safety = 0; safety < 2048; safety++)
                {
                    if (!TryReadU16(rom, cursor, out int entry))
                        return null;
                    cursor += 2;
                    if (entry == 0xFFFF)
                    {
                        complete = true;
                        return canvas;
                    }
                    if (entry == 0xFFFE)
                    {
                        if (!TryReadU16(rom, cursor, out position))
                            return null;
                        cursor += 2;
                        continue;
                    }
                    int tileOffset = (entry & 0x3FF) * 16;
                    int paletteBase = ((entry >> 10) & 7) * 4;
                    int originX = ((position / 2) & 31) * 8;
                    int originY = (position / 64) * 8;
                    if ((position & 1) != 0 || originY + 8 > canvas.Height
                        || tileOffset + 15 >= tiles.Length)
                        return null;
                    for (int y = 0; y < 8; y++)
                    {
                        for (int x = 0; x < 8; x++)
                        {
                            int pixel = ((tiles[tileOffset + y * 2] >> (7 - x)) & 1)
                                | (((tiles[tileOffset + y * 2 + 1] >> (7 - x)) & 1) << 1);
                            if (pixel == 0)
                                continue;
                            int dx = (entry & 0x4000) == 0 ? x : 7 - x;
                            int dy = (entry & 0x8000) == 0 ? y : 7 - y;
                            canvas.SetPixel(originX + dx, originY + dy, palette[paletteBase + pixel]);
                        }
                    }
                    position += 2;
                }
                return null;
            }
            finally
            {
                if (!complete)
                    canvas.Dispose();
            }
        }

        private static void DrawOozaruLayer(
            Graphics graphics,
            byte[] tileData,
            List<RuntimePlacementRecord> placements,
            int placementHeader,
            Color[] palette,
            int originX,
            int originY)
        {
            bool large = (placementHeader & 1) != 0;
            for (int placementIndex = 0; placementIndex < placements.Count; placementIndex++)
            {
                RuntimePlacementRecord placement = placements[placementIndex];
                int attr = placement.Attr & 0xFF;
                int tile = placement.Tile | ((attr & 1) << 8);
                Bitmap sprite = RenderSideLaneOamSprite(
                    tileData,
                    tile,
                    large,
                    (attr & 0x40) != 0,
                    (attr & 0x80) != 0,
                    palette);
                if (sprite == null)
                    continue;

                graphics.DrawImageUnscaled(sprite, originX + placement.X, originY + placement.Y);
                sprite.Dispose();
            }
        }

        private static Bitmap RenderSideLaneOamSprite(
            byte[] tileData,
            int tileIndex,
            bool large,
            bool hflip,
            bool vflip,
            Color[] palette)
        {
            // The System 2 display path uses the 8x8/16x16 OBJ size pair.
            // IDA $85:9626 copies bit 0 of the placement header directly to
            // the OAM size table, so a set bit means a 16x16 (2x2 tile) OBJ,
            // not the 32x32 object previously assumed here.
            return RenderRuntimeOamSprite(tileData, tileIndex, large, hflip, vflip, palette);
        }

        private static Bitmap CropTransparentBitmap(Bitmap source, int margin)
        {
            int minX = source.Width;
            int minY = source.Height;
            int maxX = -1;
            int maxY = -1;
            for (int y = 0; y < source.Height; y++)
            {
                for (int x = 0; x < source.Width; x++)
                {
                    if (source.GetPixel(x, y).A == 0)
                        continue;
                    minX = Math.Min(minX, x);
                    minY = Math.Min(minY, y);
                    maxX = Math.Max(maxX, x);
                    maxY = Math.Max(maxY, y);
                }
            }

            if (maxX < minX || maxY < minY)
                return null;

            int left = Math.Max(0, minX - margin);
            int top = Math.Max(0, minY - margin);
            int right = Math.Min(source.Width, maxX + margin + 1);
            int bottom = Math.Min(source.Height, maxY + margin + 1);
            var cropped = new Bitmap(right - left, bottom - top, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(cropped))
                graphics.DrawImageUnscaled(source, -left, -top);
            return cropped;
        }

        private static List<RuntimePlacementRecord> ParseSideLanePlacementRecords(
            byte[] rom,
            int scriptIndex,
            out int placementHeader)
        {
            placementHeader = 0;
            var records = new List<RuntimePlacementRecord>();
            if (scriptIndex < 0 || scriptIndex >= 0x80)
                return records;

            int headerOffset = GetHeaderOffset(rom);
            // IDA $9D:87D8 selects the original $1B:8000 pointer table for
            // profiles 00-27. Profiles 28-7F use the extended table at
            // $17:BA09 instead; the Great Ape display profiles live there.
            int pointerTableOffset = scriptIndex < 0x28 ? 0x0D8000 : 0x0BBA09;
            int placementBankOffset = scriptIndex < 0x28 ? 0x0D8000 : 0x0B8000;
            int pointerOffset = pointerTableOffset + headerOffset + scriptIndex * 2;
            if (!TryReadU16(rom, pointerOffset, out int address) || address < 0x8000)
                return records;

            int offset = placementBankOffset + (address - 0x8000) + headerOffset;
            if (offset < 0 || offset >= rom.Length)
                return records;

            placementHeader = rom[offset++];
            for (int safety = 0; safety < 0x100 && offset < rom.Length; safety++)
            {
                int rawY = rom[offset++];
                if (rawY == 0x80)
                    break;
                if (offset + 2 >= rom.Length)
                    break;

                int tile = rom[offset++];
                int attr = rom[offset++];
                int rawX = rom[offset++];
                records.Add(new RuntimePlacementRecord
                {
                    X = SignedByte(rawX),
                    Y = SignedByte(rawY),
                    Tile = tile,
                    Attr = attr,
                    RawX = rawX,
                    RawY = rawY
                });
            }

            return records;
        }

        private static List<System2TilePlacement> ParseSystem2RecordData(byte[] rom, int loromAddress)
        {
            var placements = new List<System2TilePlacement>();
            int bank = (loromAddress >> 16) & 0xFF;
            int address = loromAddress & 0xFFFF;
            if (!TryLoRomPointerToPcOffset(bank, address, out int pcOffset))
                return placements;

            int offset = pcOffset + GetHeaderOffset(rom);
            for (int safety = 0; safety < 0x10000 && offset + 1 < rom.Length; safety++)
            {
                int position = rom[offset] | (rom[offset + 1] << 8);
                if ((position & 0x8000) != 0)
                    break;

                offset += 2;
                if (offset >= rom.Length)
                    break;

                int countByte = rom[offset];
                if (countByte >= 0x80)
                {
                    if (offset + 3 >= rom.Length)
                        break;

                    int fillCount = rom[offset + 1] | ((countByte & 0x7F) << 8);
                    int tileIndex = rom[offset + 2];
                    int attr = rom[offset + 3];
                    offset += 4;

                    for (int i = 0; i < fillCount; i++)
                        placements.Add(CreateSystem2Placement(tileIndex, position + i * 2, attr));
                }
                else
                {
                    int count = countByte;
                    offset++;
                    for (int i = 0; i < count && offset + 1 < rom.Length; i++)
                    {
                        int tileIndex = rom[offset];
                        int attr = rom[offset + 1];
                        offset += 2;
                        placements.Add(CreateSystem2Placement(tileIndex, position + i * 2, attr));
                    }
                }
            }

            return placements;
        }

        private static System2TilePlacement CreateSystem2Placement(int tileIndex, int byteOffset, int attr)
        {
            // System 2 writes a 128-tile-wide Mode 7 map. Four independent
            // 32-column frames share each row of the buffer.
            int row = (byteOffset >> 8) & 0x7F;
            int column = (byteOffset & 0xFF) >> 1;

            return new System2TilePlacement
            {
                TileIndex = tileIndex | ((attr & 0x03) << 8),
                Row = row,
                Column = column,
                HFlip = (attr & 0x40) != 0,
                VFlip = (attr & 0x80) != 0,
                AttrLow = attr & 0x3F
            };
        }

        private static List<System2ColumnRange> FindSystem2BattlePositions(
            List<System2TilePlacement> placements,
            byte[][] tileSources)
        {
            var columns = new SortedSet<int>();
            foreach (System2TilePlacement placement in placements)
            {
                if (HasSystem2Tile(placement, tileSources))
                    columns.Add(placement.Column);
            }

            var ranges = new List<System2ColumnRange>();
            if (columns.Count == 0)
                return ranges;

            int rangeStart = columns.First();
            int previous = rangeStart;
            foreach (int column in columns.Skip(1))
            {
                if (column - previous > 3)
                {
                    ranges.Add(new System2ColumnRange(rangeStart, previous));
                    rangeStart = column;
                }

                previous = column;
            }

            ranges.Add(new System2ColumnRange(rangeStart, previous));
            return ranges;
        }

        private static Bitmap RenderSystem2Battler(
            List<System2TilePlacement> placements,
            byte[][] tileSources,
            Color[] headPalette,
            Color[][] subPalettes,
            int scale)
        {
            List<System2TilePlacement> filtered = placements
                .Where(placement => HasSystem2Tile(placement, tileSources))
                .ToList();
            if (filtered.Count == 0)
                return null;

            int minimumRow = filtered.Min(placement => placement.Row);
            int maximumRow = filtered.Max(placement => placement.Row);
            int actualMinimumColumn = filtered.Min(placement => placement.Column);
            int actualMaximumColumn = filtered.Max(placement => placement.Column);
            int width = (actualMaximumColumn - actualMinimumColumn + 1) * 8 * scale;
            int height = (maximumRow - minimumRow + 1) * 8 * scale;
            if (width <= 0 || height <= 0)
                return null;

            var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            foreach (System2TilePlacement placement in filtered)
            {
                byte[] tileData = tileSources[placement.TileSourceIndex];
                int tileOffset = placement.TileIndex * 32;
                if (tileOffset < 0 || tileOffset + 32 > tileData.Length)
                    continue;

                int subPaletteIndex = placement.AttrLow / 4;
                if (subPaletteIndex < 0 || subPaletteIndex >= subPalettes.Length)
                    subPaletteIndex = 0;
                Color[] palette = placement.TileSourceIndex == 0
                    ? headPalette
                    : subPalettes[subPaletteIndex];
                int tileX = placement.Column - actualMinimumColumn;
                int tileY = placement.Row - minimumRow;

                for (int row = 0; row < 8; row++)
                {
                    int sourceRow = placement.VFlip ? 7 - row : row;
                    byte bp0 = tileData[tileOffset + sourceRow * 2];
                    byte bp1 = tileData[tileOffset + sourceRow * 2 + 1];
                    byte bp2 = tileData[tileOffset + 16 + sourceRow * 2];
                    byte bp3 = tileData[tileOffset + 16 + sourceRow * 2 + 1];

                    for (int column = 0; column < 8; column++)
                    {
                        int sourceColumn = placement.HFlip ? column : 7 - column;
                        int pixel = ((bp0 >> sourceColumn) & 1)
                                  | (((bp1 >> sourceColumn) & 1) << 1)
                                  | (((bp2 >> sourceColumn) & 1) << 2)
                                  | (((bp3 >> sourceColumn) & 1) << 3);
                        if (pixel == 0)
                            continue;

                        Color color = palette[Math.Min(pixel, palette.Length - 1)];
                        int bitmapX = (tileX * 8 + column) * scale;
                        int bitmapY = (tileY * 8 + row) * scale;
                        for (int scaleY = 0; scaleY < scale; scaleY++)
                        {
                            for (int scaleX = 0; scaleX < scale; scaleX++)
                                bitmap.SetPixel(bitmapX + scaleX, bitmapY + scaleY, color);
                        }
                    }
                }
            }

            return bitmap;
        }

        private static bool HasSystem2Tile(System2TilePlacement placement, byte[][] tileSources)
        {
            return placement.TileSourceIndex >= 0
                && placement.TileSourceIndex < tileSources.Length
                && placement.TileIndex >= 0
                && placement.TileIndex * 32 + 32 <= tileSources[placement.TileSourceIndex].Length;
        }

        private static Bitmap RenderSystem2PoseContactSheet(
            List<System2PosePreview> previews,
            Color backgroundColor)
        {
            const int columns = 2;
            const int padding = 8;
            const int labelHeight = 18;
            int rows = (previews.Count + columns - 1) / columns;
            int previewWidth = previews.Max(preview => preview.Bitmap.Width);
            int previewHeight = previews.Max(preview => preview.Bitmap.Height);
            int cellWidth = previewWidth + padding * 2;
            int cellHeight = previewHeight + labelHeight + padding * 2;
            var sheet = new Bitmap(columns * cellWidth, rows * cellHeight, PixelFormat.Format32bppArgb);

            using (Graphics graphics = Graphics.FromImage(sheet))
            using (Brush textBrush = new SolidBrush(Color.White))
            using (Brush labelBackBrush = new SolidBrush(Color.FromArgb(180, 0, 0, 0)))
            using (Font font = new Font("Segoe UI", 8f))
            {
                graphics.Clear(backgroundColor);
                graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                graphics.PixelOffsetMode = PixelOffsetMode.Half;

                for (int i = 0; i < previews.Count; i++)
                {
                    System2PosePreview preview = previews[i];
                    int column = i % columns;
                    int row = i / columns;
                    int x = column * cellWidth;
                    int y = row * cellHeight;
                    SizeF labelSize = graphics.MeasureString(preview.Name, font);
                    graphics.FillRectangle(labelBackBrush, x + 2, y + 2, labelSize.Width + 4, labelSize.Height + 2);
                    graphics.DrawString(preview.Name, font, textBrush, x + 4, y + 3);
                    graphics.DrawImageUnscaled(
                        preview.Bitmap,
                        x + (cellWidth - preview.Bitmap.Width) / 2,
                        y + labelHeight + (cellHeight - labelHeight - preview.Bitmap.Height) / 2);
                }
            }

            return sheet;
        }

        private static Bitmap ScaleBitmapNearest(Bitmap source, int scale)
        {
            scale = Math.Max(1, scale);
            if (scale == 1)
                return source;

            Bitmap scaled = new Bitmap(source.Width * scale, source.Height * scale, PixelFormat.Format32bppArgb);
            using (Graphics graphics = Graphics.FromImage(scaled))
            {
                graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                graphics.PixelOffsetMode = PixelOffsetMode.Half;
                graphics.DrawImage(source, new Rectangle(0, 0, scaled.Width, scaled.Height));
            }

            source.Dispose();
            return scaled;
        }

        private static bool TryDecodeEditorTileSheet(
            byte[] rom,
            int spriteOffset,
            int declaredHeight,
            out byte[] renderTiles,
            out int tileCount,
            out string detail)
        {
            renderTiles = null;
            tileCount = 0;
            detail = null;

            int fileOffset = spriteOffset + GetHeaderOffset(rom);
            if (fileOffset < 0 || fileOffset >= rom.Length)
                return false;

            byte[] tiles = DecompressEditorSheetTiles(rom, fileOffset, declaredHeight);
            if (tiles == null || tiles.Length < 32)
                return false;

            int actualTileCount = tiles.Length / 32;
            int declaredTileCount = Math.Max(0, declaredHeight) * 2;
            tileCount = declaredTileCount > 0
                ? Math.Min(declaredTileCount, actualTileCount)
                : actualTileCount;
            if (tileCount <= 0)
                return false;

            GetEditorRawSheetDimensions(tileCount, out int tilesWide, out int tilesHigh);
            renderTiles = PadTileData(TrimTileData(tiles, tileCount), tilesWide * tilesHigh);
            int width = tilesWide * 8;
            int height = tilesHigh * 8;
            detail = $"the Battlers-tab source sheet at 0x{spriteOffset:X6} ({width}x{height})";
            return true;
        }

        private static byte[] DecompressEditorSheetTiles(byte[] rom, int fileOffset, int declaredHeight)
        {
            const int editorStride = 128;

            int readLength = Math.Max(0, declaredHeight) * editorStride;
            if (readLength <= 0 || fileOffset < 0 || fileOffset >= rom.Length)
                return null;

            readLength = Math.Min(readLength, rom.Length - fileOffset);
            byte[] compressedWindow = new byte[readLength];
            Buffer.BlockCopy(rom, fileOffset, compressedWindow, 0, readLength);

            byte[] decompressed = DecompressLzssStream(compressedWindow, single: false);
            return decompressed == null || decompressed.Length == 0
                ? null
                : ApplyBitplaneInterleave(decompressed);
        }

        private static byte[] DecompressLzssStream(byte[] compressedData, bool single)
        {
            if (compressedData == null || compressedData.Length < 2)
                return null;

            var chunks = new List<byte[]>();
            int source = 0;

            try
            {
                while (source < compressedData.Length)
                {
                    if (single && chunks.Count > 0)
                        break;

                    if (source + 1 >= compressedData.Length)
                        break;

                    int expectedSize = compressedData[source] | (compressedData[source + 1] << 8);
                    source += 2;

                    if (expectedSize == 0 || expectedSize == 0xFFFF)
                        continue;

                    byte[] output = new byte[expectedSize];
                    int destination = 0;

                    while (destination < expectedSize)
                    {
                        if (source >= compressedData.Length)
                            throw new IndexOutOfRangeException();

                        byte flags = compressedData[source++];
                        for (int bit = 0; bit < 8 && destination < expectedSize; bit++)
                        {
                            bool isLiteral = (flags & 1) != 0;
                            flags >>= 1;

                            if (isLiteral)
                            {
                                if (source >= compressedData.Length)
                                    throw new IndexOutOfRangeException();

                                output[destination++] = compressedData[source++];
                            }
                            else
                            {
                                if (source + 1 >= compressedData.Length)
                                    throw new IndexOutOfRangeException();

                                int command = compressedData[source] | (compressedData[source + 1] << 8);
                                source += 2;

                                int count = (command & 0x0F) + 3;
                                int displacement = command >> 4;
                                int sourcePosition = destination - displacement;

                                for (int i = 0; i < count && destination < expectedSize; i++)
                                {
                                    int readPosition = sourcePosition + i;
                                    output[destination++] = readPosition >= 0 ? output[readPosition] : (byte)0;
                                }
                            }
                        }
                    }

                    chunks.Add(output);
                }
            }
            catch (IndexOutOfRangeException)
            {
                if (chunks.Count == 0)
                    return compressedData;
            }

            byte[] decompressed = chunks.SelectMany(chunk => chunk).ToArray();
            Array.Resize(ref decompressed, compressedData.Length);
            return decompressed;
        }

        private static void CopyTilePixels(
            byte[] source,
            int sourceWidth,
            int sourceHeight,
            int sourceTileIndex,
            byte[] destination,
            int destinationWidth,
            int destinationHeight,
            int destinationX,
            int destinationY)
        {
            const int tileSize = 8;
            int sourceTilesWide = sourceWidth / tileSize;
            int sourceTileX = (sourceTileIndex % sourceTilesWide) * tileSize;
            int sourceTileY = (sourceTileIndex / sourceTilesWide) * tileSize;
            if (sourceTileY + tileSize > sourceHeight)
                return;

            for (int y = 0; y < tileSize; y++)
            {
                int src = (sourceTileY + y) * sourceWidth + sourceTileX;
                int dst = (destinationY + y) * destinationWidth + destinationX;
                if (dst < 0 || dst + tileSize > destination.Length || destinationY + y >= destinationHeight)
                    continue;

                Buffer.BlockCopy(source, src, destination, dst, tileSize);
            }
        }

        private static byte[] Decode4BppPlanarToLinearPixels(byte[] data, int width)
        {
            return BlocksToLinear(Decode4BppPlanarBlocks(data), width, 8);
        }

        private static byte[] Decode4BppPlanarBlocks(byte[] input)
        {
            if (input == null || input.Length == 0)
                return Array.Empty<byte>();

            int outputSize = input.Length * 2;
            if (outputSize % 64 != 0)
                outputSize += 64 - (outputSize % 64);

            byte[] output = new byte[outputSize];
            int outIndex = 0;
            int inputIndex = 0;

            while (inputIndex + 31 < input.Length && outIndex + 63 < output.Length)
            {
                for (int row = 0; row < 8; row++)
                {
                    byte bp0 = input[inputIndex + row * 2];
                    byte bp1 = input[inputIndex + row * 2 + 1];
                    byte bp2 = input[inputIndex + 16 + row * 2];
                    byte bp3 = input[inputIndex + 16 + row * 2 + 1];

                    for (int col = 0; col < 8; col++)
                    {
                        int shift = 7 - col;
                        output[outIndex++] = (byte)(
                            ((bp0 >> shift) & 1)
                            | (((bp1 >> shift) & 1) << 1)
                            | (((bp2 >> shift) & 1) << 2)
                            | (((bp3 >> shift) & 1) << 3));
                    }
                }

                inputIndex += 32;
            }

            return output;
        }

        private static byte[] BlocksToLinear(byte[] input, int width, int tileWidth)
        {
            int size = input.Length;
            byte[] output = new byte[size];
            int blockSize = tileWidth * tileWidth;
            int blockCount = size / blockSize;
            int sourceBlock = 0;
            int destinationStart = 0;

            while (sourceBlock < blockCount)
            {
                if ((destinationStart % width) == 0 && destinationStart > 0)
                    destinationStart += width * (tileWidth - 1);

                for (int pixel = 0; pixel < blockSize; pixel++)
                {
                    int destination = destinationStart + (pixel & (tileWidth - 1)) + width * (pixel / tileWidth);
                    if (destination < size)
                        output[destination] = input[sourceBlock * blockSize + pixel];
                }

                destinationStart += tileWidth;
                sourceBlock++;
            }

            return output;
        }

        private static Bitmap RenderIndexedPixels(byte[] pixels, int width, int height, Color[] palette, int scale, bool transparentZero)
        {
            Bitmap bitmap = new Bitmap(width * scale, height * scale, PixelFormat.Format32bppArgb);

            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int pixel = pixels[y * width + x];
                    if (transparentZero && pixel == 0)
                        continue;

                    Color color = palette[Math.Min(pixel, palette.Length - 1)];
                    int baseX = x * scale;
                    int baseY = y * scale;

                    for (int scaleY = 0; scaleY < scale; scaleY++)
                        for (int scaleX = 0; scaleX < scale; scaleX++)
                            bitmap.SetPixel(baseX + scaleX, baseY + scaleY, color);
                }
            }

            return bitmap;
        }

        private static bool TryRenderEngineBattler(byte[] rom, int spriteIndex, Color[] palette, int scale, out Bitmap bitmap, out string detail)
        {
            bitmap = null;
            detail = null;

            if (spriteIndex < 0 || spriteIndex >= InnerSpriteTableCount)
                return false;

            int[] spriteToOuter = GetSpriteIdxToOuterEntry(rom);
            int outerIndex = spriteToOuter[spriteIndex];
            if (outerIndex < 0 || outerIndex >= BattlerLayoutEntryCount)
                return false;

            if (!TryReadInnerSpriteOffset(rom, spriteIndex, out int spritePcOffset))
                return false;

            int fileOffset = spritePcOffset + GetHeaderOffset(rom);
            byte[] decompressed = DecompressPortraitLzss(rom, fileOffset);
            if (decompressed == null || decompressed.Length < 32)
                return false;

            byte[] tiles = ApplyBitplaneInterleave(decompressed);
            List<TilePlacement> placements = ParseBattlerCommandStream(rom, outerIndex);
            if (placements.Count == 0)
                return false;

            Color[] battlePalette = ReadPaletteByOuterEntry(rom, outerIndex);

            bitmap = RenderAssembledBattler(placements, tiles, battlePalette, scale);
            if (bitmap == null)
                return false;

            detail = $"sprite index {spriteIndex:D2}, outer layout {outerIndex:D2}, graphics 0x{spritePcOffset:X6}, battle palette table";
            return true;
        }

        private static bool TryRenderRawEditorSheet(
            byte[] rom,
            int spriteOffset,
            int declaredHeight,
            Color[] palette,
            int scale,
            out Bitmap bitmap,
            out string detail)
        {
            bitmap = null;
            detail = null;

            if (!TryDecodeEditorTileSheet(
                rom,
                spriteOffset,
                declaredHeight,
                out byte[] renderTiles,
                out int tileCount,
                out string decodeDetail))
                return false;

            GetEditorRawSheetDimensions(tileCount, out int tilesWide, out int tilesHigh);
            bitmap = Render4bppTiles(renderTiles, tilesWide, tilesHigh, palette, scale, false);
            detail = decodeDetail;
            return true;
        }

        private static bool TryReadEditorPalette(byte[] rom, string paletteOffsetText, out int paletteOffset)
        {
            paletteOffset = 0;

            if (!TryParseNumericValue(paletteOffsetText, out int parsedOffset))
                return false;

            paletteOffset = parsedOffset;
            int fileOffset = paletteOffset + GetHeaderOffset(rom);
            return fileOffset >= 0 && fileOffset + 31 < rom.Length;
        }

        private static Color[] ReadPaletteByOuterEntry(byte[] rom, int outerIndex)
        {
            if (outerIndex < 0 || outerIndex >= BattlerLayoutEntryCount)
                return CreateGrayscalePalette();

            int headerOffset = GetHeaderOffset(rom);
            int tableOffset = BattlerPaletteTableOffset + headerOffset;
            if (tableOffset < 0 || tableOffset + outerIndex * 2 + 1 >= rom.Length)
                return CreateGrayscalePalette();

            int pointer = rom[tableOffset + outerIndex * 2] | (rom[tableOffset + outerIndex * 2 + 1] << 8);
            if (pointer < 0x8000)
                return CreateGrayscalePalette();

            int palettePointerOffset = 0x04 * 0x8000 + (pointer - 0x8000) + headerOffset;
            if (palettePointerOffset < 0 || palettePointerOffset + 2 >= rom.Length)
                return CreateGrayscalePalette();

            int address = rom[palettePointerOffset] | (rom[palettePointerOffset + 1] << 8);
            int bank = rom[palettePointerOffset + 2];
            if (address < 0x8000)
                return CreateGrayscalePalette();

            int pcOffset = (bank & 0x7F) * 0x8000 + (address - 0x8000);
            int fileOffset = pcOffset + headerOffset;
            if (fileOffset < 0 || fileOffset + 31 >= rom.Length)
                return CreateGrayscalePalette();

            return ReadRomPaletteBGR555(rom, fileOffset);
        }

        private static int[] GetSpriteIdxToOuterEntry(byte[] rom)
        {
            int headerOffset = GetHeaderOffset(rom);
            int[] spriteToOuter = new int[InnerSpriteTableCount];
            for (int i = 0; i < spriteToOuter.Length; i++)
                spriteToOuter[i] = -1;

            int outerBase = 0x020FEF + headerOffset;
            int innerBase = 0x913F;
            if (outerBase < 0 || outerBase + BattlerLayoutEntryCount * 2 > rom.Length)
                return spriteToOuter;

            for (int outerIndex = 0; outerIndex < BattlerLayoutEntryCount; outerIndex++)
            {
                int ptr = rom[outerBase + outerIndex * 2] | (rom[outerBase + outerIndex * 2 + 1] << 8);
                int innerIndex = (ptr - innerBase) / 3;
                if (innerIndex >= 0 && innerIndex < InnerSpriteTableCount && spriteToOuter[innerIndex] < 0)
                    spriteToOuter[innerIndex] = outerIndex;
            }

            return spriteToOuter;
        }

        private static bool TryReadInnerSpriteOffset(byte[] rom, int spriteIndex, out int pcOffset)
        {
            pcOffset = 0;
            if (spriteIndex < 0 || spriteIndex >= InnerSpriteTableCount)
                return false;

            int entryOffset = InnerSpriteTableOffset + GetHeaderOffset(rom) + spriteIndex * 3;
            if (entryOffset < 0 || entryOffset + 2 >= rom.Length)
                return false;

            int address = rom[entryOffset] | (rom[entryOffset + 1] << 8);
            int bank = rom[entryOffset + 2];
            if (address < 0x8000)
                return false;

            pcOffset = (bank & 0x7F) * 0x8000 + (address - 0x8000);
            return true;
        }

        private static List<TilePlacement> ParseBattlerCommandStream(byte[] rom, int battlerEntryIndex)
        {
            int headerOffset = GetHeaderOffset(rom);
            int tableOffset = BattlerLayoutTableOffset + headerOffset;
            if (tableOffset < 0 || tableOffset + battlerEntryIndex * 2 + 1 >= rom.Length)
                return new List<TilePlacement>();

            int ptr = rom[tableOffset + battlerEntryIndex * 2] | (rom[tableOffset + battlerEntryIndex * 2 + 1] << 8);
            int streamOffset = 0x04 * 0x8000 + (ptr - 0x8000) + headerOffset;
            if (streamOffset < 0 || streamOffset >= rom.Length)
                return new List<TilePlacement>();

            var placements = new List<TilePlacement>();
            int y = 0;
            int offset = streamOffset;

            while (offset + 1 < rom.Length)
            {
                int dest = rom[offset] | (rom[offset + 1] << 8);
                int command;

                if ((dest & 0x8000) != 0)
                {
                    command = dest;
                    offset += 2;
                }
                else
                {
                    y = dest;
                    offset += 2;
                    if (offset + 1 >= rom.Length)
                        break;

                    command = rom[offset] | (rom[offset + 1] << 8);
                    offset += 2;
                }

                int count = command & 0xFF;
                int op = (command >> 8) & 3;
                if (op == 3)
                    break;

                if (op == 0)
                {
                    for (int i = 0; i < count && offset < rom.Length; i++)
                    {
                        placements.Add(CreateTilePlacement(rom[offset++], y));
                        y += 2;
                    }
                }
                else if (op == 1)
                {
                    if (offset >= rom.Length)
                        break;

                    int tile = rom[offset++];
                    for (int i = 0; i < count; i++)
                    {
                        placements.Add(CreateTilePlacement(tile, y));
                        y += 2;
                    }
                }
                else if (op == 2)
                {
                    if (offset >= rom.Length)
                        break;

                    int startTile = rom[offset++];
                    for (int i = 0; i < count; i++)
                    {
                        placements.Add(CreateTilePlacement(startTile + i, y));
                        y += 2;
                    }
                }
            }

            return placements;
        }

        private static TilePlacement CreateTilePlacement(int tileIndex, int y)
        {
            return new TilePlacement
            {
                TileIndex = tileIndex,
                Col = (y & 0xFF) >> 1,
                Row = y >> 8
            };
        }

        private static Bitmap RenderAssembledBattler(List<TilePlacement> placements, byte[] tileData, Color[] palette, int scale)
        {
            int tileCount = tileData.Length / 32;
            if (placements.Count == 0)
                return null;

            int minRow = int.MaxValue;
            int maxRow = int.MinValue;
            int minCol = int.MaxValue;
            int maxCol = int.MinValue;

            foreach (TilePlacement placement in placements)
            {
                if (placement.TileIndex < 0 || placement.TileIndex >= tileCount)
                    continue;

                minRow = Math.Min(minRow, placement.Row);
                maxRow = Math.Max(maxRow, placement.Row);
                minCol = Math.Min(minCol, placement.Col);
                maxCol = Math.Max(maxCol, placement.Col);
            }

            if (minRow > maxRow)
                return null;

            int width = (maxCol - minCol + 1) * 8 * scale;
            int height = (maxRow - minRow + 1) * 8 * scale;
            Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);

            foreach (TilePlacement placement in placements)
            {
                if (placement.TileIndex < 0 || placement.TileIndex >= tileCount)
                    continue;

                int tileOffset = placement.TileIndex * 32;
                int tileX = placement.Col - minCol;
                int tileY = placement.Row - minRow;
                DrawTile(bitmap, tileData, tileOffset, palette, tileX * 8, tileY * 8, scale, true);
            }

            return bitmap;
        }

        private static List<EditorBattlerPoseList> BuildEditorBattlerPoseListIndex(byte[] rom, int headerOffset)
        {
            var poseLists = new List<EditorBattlerPoseList>();
            int fileOffset = EditorBattlerPointerStreamOffset + headerOffset;

            for (int tableIndex = 0; tableIndex < EditorBattlerPointerStreamMaxEntries; tableIndex++)
            {
                if (fileOffset + 2 >= rom.Length)
                    break;

                int address = rom[fileOffset] | (rom[fileOffset + 1] << 8);
                int bank = rom[fileOffset + 2];
                fileOffset += 3;

                if (TryParseEditorBattlerPoseList(rom, headerOffset, tableIndex, bank, address, out EditorBattlerPoseList poseList))
                    poseLists.Add(poseList);
            }

            return poseLists;
        }

        private static List<EditorBattlerPoseList> SelectEditorBattlerPoseListsForSprite(
            IEnumerable<EditorBattlerPoseList> poseLists,
            int spriteOffset,
            int nextSpriteOffset)
        {
            int lowerBound = Math.Max(0, spriteOffset - EditorBattlerPoseBackWindow);

            return poseLists
                .Where(item => item.PcOffset >= lowerBound && item.PcOffset < nextSpriteOffset)
                .OrderBy(item => item.TableIndex)
                .ToList();
        }

        private static bool TryParseEditorBattlerPoseList(
            byte[] rom,
            int headerOffset,
            int tableIndex,
            int bank,
            int address,
            out EditorBattlerPoseList poseList)
        {
            poseList = null;

            if (TryDecodeEditorBattlerChunk(rom, headerOffset, bank, address, out _, out _, out _))
                return false;

            if (!TryLoRomPointerToPcOffset(bank, address, out int pcOffset))
                return false;

            int fileOffset = pcOffset + headerOffset;
            if (fileOffset < 0 || fileOffset + 1 >= rom.Length)
                return false;

            var result = new EditorBattlerPoseList
            {
                TableIndex = tableIndex,
                Bank = bank,
                Address = address,
                PcOffset = pcOffset
            };

            int cursor = fileOffset;
            for (int partIndex = 0; partIndex < 20; partIndex++)
            {
                if (cursor + 1 >= rom.Length)
                    return false;

                int partAddress = rom[cursor] | (rom[cursor + 1] << 8);
                cursor += 2;

                if (partAddress == 0)
                    break;

                if (!TryDecodeEditorBattlerChunk(rom, headerOffset, bank, partAddress, out byte[] tileData, out int tileCount, out int partPcOffset))
                    return false;

                result.Parts.Add(new EditorBattlerPosePart
                {
                    Bank = bank,
                    Address = partAddress,
                    PcOffset = partPcOffset,
                    TileData = tileData,
                    TileCount = tileCount
                });
            }

            if (result.Parts.Count <= 0 || result.TotalTileCount <= 0 || result.TotalTileCount > 96)
                return false;

            poseList = result;
            return true;
        }

        private static bool TryDecodeEditorBattlerChunk(
            byte[] rom,
            int headerOffset,
            int bank,
            int address,
            out byte[] tileData,
            out int tileCount,
            out int pcOffset)
        {
            tileData = null;
            tileCount = 0;
            pcOffset = 0;

            if (!TryLoRomPointerToPcOffset(bank, address, out pcOffset))
                return false;

            int fileOffset = pcOffset + headerOffset;
            if (fileOffset < 0 || fileOffset + 1 >= rom.Length)
                return false;

            int expectedSize = rom[fileOffset] | (rom[fileOffset + 1] << 8);
            if (expectedSize <= 0 || expectedSize > EditorBattlerMaxChunkDecompressedSize || (expectedSize % 32) != 0)
                return false;

            byte[] raw = DecompressPortraitLzss(rom, fileOffset);
            if (raw == null || raw.Length != expectedSize || raw.Length < 32)
                return false;

            tileData = ApplyBitplaneInterleave(raw);
            tileCount = tileData.Length / 32;
            return tileCount > 0;
        }

        private static Bitmap RenderEditorBattlerPoseListContactSheet(List<EditorBattlerPoseList> poseLists, Color[] palette, int scale)
        {
            var previews = new List<Bitmap>();

            try
            {
                int maxWidth = 1;
                int maxHeight = 1;

                foreach (EditorBattlerPoseList poseList in poseLists)
                {
                    Bitmap preview = RenderEditorBattlerPoseListPreview(poseList, palette, scale);
                    previews.Add(preview);
                    maxWidth = Math.Max(maxWidth, preview.Width);
                    maxHeight = Math.Max(maxHeight, preview.Height);
                }

                int labelHeight = 18;
                int padding = 8;
                int columns = Math.Min(EditorBattlerPosePreviewMaxColumns, Math.Max(1, previews.Count));
                int rows = (previews.Count + columns - 1) / columns;
                int cellWidth = maxWidth + padding * 2;
                int cellHeight = maxHeight + labelHeight + padding * 2;
                Bitmap sheet = new Bitmap(columns * cellWidth, rows * cellHeight, PixelFormat.Format32bppArgb);

                using (Graphics graphics = Graphics.FromImage(sheet))
                using (Brush textBrush = new SolidBrush(Color.White))
                using (Font font = new Font("Segoe UI", 8f))
                {
                    graphics.Clear(Color.Transparent);
                    graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                    graphics.PixelOffsetMode = PixelOffsetMode.Half;

                    for (int i = 0; i < previews.Count; i++)
                    {
                        int column = i % columns;
                        int row = i / columns;
                        int x = column * cellWidth + padding;
                        int y = row * cellHeight + padding;
                        EditorBattlerPoseList poseList = poseLists[i];
                        graphics.DrawString($"tbl {poseList.TableIndex:D3}  {poseList.TotalTileCount} tiles", font, textBrush, x, y);
                        graphics.DrawImageUnscaled(previews[i], x, y + labelHeight);
                    }
                }

                return sheet;
            }
            finally
            {
                foreach (Bitmap preview in previews)
                    preview.Dispose();
            }
        }

        private static Bitmap RenderEditorBattlerPoseListPreview(EditorBattlerPoseList poseList, Color[] palette, int scale)
        {
            var partImages = new List<Bitmap>();

            try
            {
                int maxWidth = 1;
                int totalHeight = 0;
                int gap = 2 * scale;

                foreach (EditorBattlerPosePart part in poseList.Parts)
                {
                    Bitmap partImage = Render4bppTiles(part.TileData, part.TileCount, 1, palette, scale, true);
                    partImages.Add(partImage);
                    maxWidth = Math.Max(maxWidth, partImage.Width);
                    totalHeight += partImage.Height + gap;
                }

                totalHeight = Math.Max(1, totalHeight - gap);
                Bitmap preview = new Bitmap(maxWidth, totalHeight, PixelFormat.Format32bppArgb);

                using (Graphics graphics = Graphics.FromImage(preview))
                {
                    graphics.Clear(Color.Transparent);
                    graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
                    graphics.PixelOffsetMode = PixelOffsetMode.Half;

                    int y = 0;
                    foreach (Bitmap partImage in partImages)
                    {
                        graphics.DrawImageUnscaled(partImage, 0, y);
                        y += partImage.Height + gap;
                    }
                }

                return preview;
            }
            finally
            {
                foreach (Bitmap partImage in partImages)
                    partImage.Dispose();
            }
        }

        private static Bitmap Render4bppTiles(byte[] tileData, int tilesWide, int tilesHigh, Color[] palette, int scale, bool transparentZero)
        {
            int width = tilesWide * 8 * scale;
            int height = tilesHigh * 8 * scale;
            Bitmap bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);

            int tileIndex = 0;
            for (int tileY = 0; tileY < tilesHigh; tileY++)
            {
                for (int tileX = 0; tileX < tilesWide; tileX++)
                {
                    int tileOffset = tileIndex * 32;
                    if (tileOffset + 32 > tileData.Length)
                        return bitmap;

                    DrawTile(bitmap, tileData, tileOffset, palette, tileX * 8, tileY * 8, scale, transparentZero);
                    tileIndex++;
                }
            }

            return bitmap;
        }

        private static void DrawTile(Bitmap bitmap, byte[] tileData, int tileOffset, Color[] palette, int x, int y, int scale, bool transparentZero)
        {
            for (int row = 0; row < 8; row++)
            {
                byte bp0 = tileData[tileOffset + row * 2];
                byte bp1 = tileData[tileOffset + row * 2 + 1];
                byte bp2 = tileData[tileOffset + 16 + row * 2];
                byte bp3 = tileData[tileOffset + 16 + row * 2 + 1];

                for (int col = 0; col < 8; col++)
                {
                    int shift = 7 - col;
                    int pixel = ((bp0 >> shift) & 1)
                              | (((bp1 >> shift) & 1) << 1)
                              | (((bp2 >> shift) & 1) << 2)
                              | (((bp3 >> shift) & 1) << 3);

                    if (transparentZero && pixel == 0)
                        continue;

                    Color color = palette[Math.Min(pixel, palette.Length - 1)];
                    int baseX = (x + col) * scale;
                    int baseY = (y + row) * scale;

                    for (int scaleY = 0; scaleY < scale; scaleY++)
                        for (int scaleX = 0; scaleX < scale; scaleX++)
                            bitmap.SetPixel(baseX + scaleX, baseY + scaleY, color);
                }
            }
        }

        private static byte[] DecompressPortraitLzss(byte[] rom, int offset)
        {
            if (offset < 0 || offset + 2 > rom.Length)
                return null;

            int expectedSize = rom[offset] | (rom[offset + 1] << 8);
            if (expectedSize <= 0 || expectedSize > 0x20000)
                return null;

            byte[] output = new byte[expectedSize];
            int source = offset + 2;
            int destination = 0;
            int bitCount = 0;
            byte flags = 0;

            while (destination < expectedSize && source < rom.Length)
            {
                if (bitCount == 0)
                {
                    flags = rom[source++];
                    bitCount = 8;
                }

                bitCount--;
                bool isLiteral = (flags & 1) != 0;
                flags >>= 1;

                if (isLiteral)
                {
                    if (source >= rom.Length)
                        break;

                    output[destination++] = rom[source++];
                }
                else
                {
                    if (source + 1 >= rom.Length)
                        break;

                    byte b1 = rom[source];
                    byte b2 = rom[source + 1];
                    source += 2;

                    int count = (b1 & 0x0F) + 3;
                    int displacement = ((b1 | (b2 << 8)) >> 4);
                    int sourcePosition = destination - displacement;

                    for (int i = 0; i < count && destination < expectedSize; i++)
                    {
                        int readPosition = sourcePosition + i;
                        output[destination++] = readPosition >= 0 ? output[readPosition] : (byte)0;
                    }
                }
            }

            return destination >= expectedSize ? output : null;
        }

        private static byte[] ApplyBitplaneInterleave(byte[] data)
        {
            byte[] result = new byte[data.Length];
            for (int chunk = 0; chunk + 15 < data.Length; chunk += 16)
            {
                for (int i = 0; i < 8; i++)
                {
                    result[chunk + i * 2] = data[chunk + i];
                    result[chunk + i * 2 + 1] = data[chunk + 8 + i];
                }
            }

            return result;
        }

        private static Color[] ReadRomPaletteBGR555(byte[] rom, int offset)
        {
            Color[] palette = new Color[16];
            for (int i = 0; i < palette.Length; i++)
            {
                if (offset + i * 2 + 1 >= rom.Length)
                    break;

                int bgr = rom[offset + i * 2] | (rom[offset + i * 2 + 1] << 8);
                int r = bgr & 0x1F;
                int g = (bgr >> 5) & 0x1F;
                int b = (bgr >> 10) & 0x1F;

                r = (r << 3) | (r >> 2);
                g = (g << 3) | (g >> 2);
                b = (b << 3) | (b >> 2);
                palette[i] = Color.FromArgb(r, g, b);
            }

            return palette;
        }

        private static Color[] CreateGrayscalePalette()
        {
            Color[] palette = new Color[16];
            for (int i = 0; i < palette.Length; i++)
            {
                int gray = i * 17;
                palette[i] = Color.FromArgb(gray, gray, gray);
            }

            return palette;
        }

        private static bool TryParseNumericValue(string text, out int value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text))
                return false;

            text = text.Trim();
            if (text.StartsWith("&H", StringComparison.OrdinalIgnoreCase))
                return int.TryParse(text.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return int.TryParse(text.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
            if (text.Any(c => (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f')))
                return int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);

            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        private static int GetNextDistinctEditorSpriteOffset(IReadOnlyList<int> offsets, int spriteOffset, int fallbackOffset)
        {
            if (offsets != null)
            {
                foreach (int offset in offsets.OrderBy(item => item))
                {
                    if (offset > spriteOffset)
                        return offset;
                }
            }

            return fallbackOffset;
        }

        private static int GetEditorSpriteMatchEndOffset(byte[] rom, int spriteOffset, int nextSpriteOffset, int declaredHeight)
        {
            int romDataLength = rom.Length - GetHeaderOffset(rom);
            int sheetHeight = Math.Max(Math.Max(0, declaredHeight), 256);
            long sheetWindowEnd = (long)spriteOffset + sheetHeight * 128L;
            long boundedEnd = Math.Min((long)nextSpriteOffset, Math.Min(sheetWindowEnd, romDataLength));
            if (boundedEnd <= spriteOffset)
                boundedEnd = Math.Min((long)romDataLength, (long)spriteOffset + 1);

            return (int)boundedEnd;
        }

        private static byte[] TrimTileData(byte[] tiles, int tileCount)
        {
            int length = Math.Max(0, Math.Min(tiles.Length, tileCount * 32));
            byte[] result = new byte[length];
            Buffer.BlockCopy(tiles, 0, result, 0, length);
            return result;
        }

        private static byte[] PadTileData(byte[] tiles, int tileCount)
        {
            int length = Math.Max(0, tileCount * 32);
            byte[] result = new byte[length];
            Buffer.BlockCopy(tiles, 0, result, 0, Math.Min(tiles.Length, length));
            return result;
        }

        private static void GetEditorRawSheetDimensions(int tileCount, out int tilesWide, out int tilesHigh)
        {
            tilesWide = Math.Min(16, Math.Max(1, tileCount));
            tilesHigh = Math.Max(1, (tileCount + tilesWide - 1) / tilesWide);
        }

        private static bool TryLoRomPointerToPcOffset(int bank, int address, out int pcOffset)
        {
            pcOffset = 0;
            if (address < 0x8000)
                return false;

            pcOffset = (bank & 0x7F) * 0x8000 + (address & 0x7FFF);
            return pcOffset >= 0;
        }

        private static bool TryReadU16(byte[] rom, int offset, out int value)
        {
            value = 0;
            if (offset < 0 || offset + 1 >= rom.Length)
                return false;

            value = rom[offset] | (rom[offset + 1] << 8);
            return true;
        }

        private static bool TryReadPointer24(byte[] rom, int offset, out int bank, out int address)
        {
            bank = 0;
            address = 0;
            if (offset < 0 || offset + 2 >= rom.Length)
                return false;

            address = rom[offset] | (rom[offset + 1] << 8);
            bank = rom[offset + 2];
            return true;
        }

        private static int SignedByte(int value)
        {
            value &= 0xFF;
            return value >= 0x80 ? value - 0x100 : value;
        }

        private static int GetHeaderOffset(byte[] rom)
        {
            return rom.Length % 0x8000;
        }

        private struct System2TilePlacement
        {
            public int TileIndex;
            public int TileSourceIndex;
            public int Row;
            public int Column;
            public bool HFlip;
            public bool VFlip;
            public int AttrLow;
        }

        private sealed class System2CompositeDefinition
        {
            public System2CompositeDefinition(string name, params int[] dataSetIndices)
            {
                Name = name;
                DataSetIndices = dataSetIndices;
            }

            public string Name { get; }
            public int[] DataSetIndices { get; }
        }

        private sealed class System2ColumnRange
        {
            public System2ColumnRange(int minimum, int maximum)
            {
                Minimum = minimum;
                Maximum = maximum;
            }

            public int Minimum { get; }
            public int Maximum { get; }
        }

        private sealed class System2PosePreview
        {
            public string Name { get; set; }
            public Bitmap Bitmap { get; set; }
        }

        private struct TilePlacement
        {
            public int TileIndex;
            public int Row;
            public int Col;
        }

        private sealed class RuntimeGroup
        {
            public int Index { get; set; }
            public int GfxBank { get; set; }
            public int GfxAddress { get; set; }
            public int GfxListPcOffset { get; set; }
            public int PlacementBank { get; set; }
            public int PlacementAddress { get; set; }
            public int PlacementListPcOffset { get; set; }
            public int TileBase { get; set; }
            public int EmitAttrXor { get; set; }
        }

        private sealed class RuntimePlacementRecord
        {
            public int X { get; set; }
            public int Y { get; set; }
            public int Tile { get; set; }
            public int Attr { get; set; }
            public int RawX { get; set; }
            public int RawY { get; set; }
        }

        private sealed class RuntimeSpriteImage
        {
            public int X { get; set; }
            public int Y { get; set; }
            public Bitmap Bitmap { get; set; }
        }

        private sealed class RuntimePosePreview
        {
            public int Index { get; set; }
            public List<int> AliasIndexes { get; } = new List<int>();
            public Bitmap Bitmap { get; set; }
            public int RecordCount { get; set; }
            public int TileCount { get; set; }
        }

        private sealed class EditorBattlerPosePart
        {
            public int Bank { get; set; }
            public int Address { get; set; }
            public int PcOffset { get; set; }
            public byte[] TileData { get; set; }
            public int TileCount { get; set; }
        }

        private sealed class EditorBattlerPoseList
        {
            public int TableIndex { get; set; }
            public int Bank { get; set; }
            public int Address { get; set; }
            public int PcOffset { get; set; }
            public List<EditorBattlerPosePart> Parts { get; } = new List<EditorBattlerPosePart>();
            public int TotalTileCount => Parts.Sum(item => item.TileCount);
        }
    }
}
