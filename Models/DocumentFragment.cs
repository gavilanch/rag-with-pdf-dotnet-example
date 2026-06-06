using Azure.Search.Documents.Indexes;

namespace Day26_RagWithPdf.Models
{
    public class DocumentFragment
    {
        [SimpleField(IsKey = true, IsFilterable = true)]
        public string Id { get; set; }

        public string Content { get; set; } = null!;
        
        [SimpleField(IsFilterable = true)]
        public int FragmentNumber { get; set; }
        
        [VectorSearchField(VectorSearchDimensions = 1536, VectorSearchProfileName = "vector-profile")]
        public float[] Embedding { get; set; } = [];
    }
}
