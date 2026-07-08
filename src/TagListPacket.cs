using System;
using System.Collections.Generic;
using ProtoBuf;
using Vintagestory.API.MathTools;

namespace BuildersInventory
{
    // Syncs a player's container tags, both directions (client->server on tag/untag,
    // server->client on join). Positions are flattened into x,y,z triples.
    [ProtoContract]
    public class TagListPacket
    {
        [ProtoMember(1)] public int[] Coords = Array.Empty<int>();

        public static TagListPacket FromPositions(List<BlockPos> positions)
        {
            var coords = new int[positions.Count * 3];
            for (int i = 0; i < positions.Count; i++)
            {
                coords[i * 3] = positions[i].X;
                coords[i * 3 + 1] = positions[i].Y;
                coords[i * 3 + 2] = positions[i].Z;
            }
            return new TagListPacket { Coords = coords };
        }

        public List<BlockPos> ToPositions()
        {
            var list = new List<BlockPos>();
            if (Coords == null) return list;
            for (int i = 0; i + 2 < Coords.Length; i += 3)
                list.Add(new BlockPos(Coords[i], Coords[i + 1], Coords[i + 2]));
            return list;
        }
    }
}
