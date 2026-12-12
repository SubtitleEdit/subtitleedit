namespace Nikse.SubtitleEdit.Core.ContainerFormats.Ebml
{
    internal readonly struct Element
    {
        public ElementId Id { get; }

        public long DataPosition { get; }

        public long DataSize { get; }

        public Element(ElementId id, long dataPosition, long dataSize)
        {
            Id = id;
            DataPosition = dataPosition;
            DataSize = dataSize;
        }

        public long EndPosition
        {
            get
            {
                return DataPosition + DataSize;
            }
        }

        public override string ToString()
        {
            return string.Format(@"{0} ({1})", Id, DataSize);
        }
    }
}
