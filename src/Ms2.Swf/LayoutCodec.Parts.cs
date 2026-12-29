using System.Text.Json.Nodes;

namespace Ms2.Swf;

public static partial class LayoutCodec
{
    internal sealed partial class Reader
    {
        /// <summary>The node whose bytes run from <paramref name="start"/> to <paramref name="end"/>.</summary>
        public JsonNode Tree(int start, int end) => Part(start, end, static (Reader r, ref int p) => r.Node(ref p));

        // a part of the layout or of a library entry, left as bytes; nothing for a null
        JsonNode PartNode(ref int p)
        {
            if (p < length && (Tag)b[p] is not (Tag.Object or Tag.Array)) return Node(ref p);
            int start = p;
            Skip(ref p);
            Skipped += p - start;
            return JsonValue.Create(new LayoutPart(this, start, p));
        }

        public void ImageRows(int start, int end, List<LayoutImages.Image> to) => Part(start, end, (Reader r, ref int p) =>
        {
            for (int n = r.Rows(ref p); n > 0; n--)
            {
                var row = new LayoutImages.Image();
                for (int k = r.Fields(ref p); k > 0; k--)
                    switch (r.Key(ref p))
                    {
                        case "id": row = row with { Id = r.I(ref p, 0) }; break;
                        case "file": row = row with { File = r.Text(ref p) }; break;
                        case "width": row = row with { Width = r.I(ref p, 0) }; break;
                        case "height": row = row with { Height = r.I(ref p, 0) }; break;
                        default: r.Skip(ref p); break;
                    }
                to.Add(row);
            }
            return true;
        });

        public void PieceRows(int start, int end, List<LayoutImages.Piece> to) => Part(start, end, (Reader r, ref int p) =>
        {
            for (int n = r.Rows(ref p); n > 0; n--)
            {
                int id = 0, image = 0; float x = 0, y = 0, w = 0, h = 0;
                for (int k = r.Fields(ref p); k > 0; k--)
                    switch (r.Key(ref p))
                    {
                        case "id": id = r.I(ref p, 0); break;
                        case "image": image = r.I(ref p, 0); break;
                        case "x": x = r.F(ref p, 0); break;
                        case "y": y = r.F(ref p, 0); break;
                        case "w": w = r.F(ref p, 0); break;
                        case "h": h = r.F(ref p, 0); break;
                        default: r.Skip(ref p); break;
                    }
                to.Add(new LayoutImages.Piece(id, image, x, y, w, h));
            }
            return true;
        });

        int Rows(ref int p) => TagAt(ref p) == Tag.Array ? Count(ref p) : throw new InvalidDataException("layout: images are not a list");
        int Fields(ref int p) => TagAt(ref p) == Tag.Object ? Count(ref p) : throw new InvalidDataException("layout: an image is not an object");
    }
}
