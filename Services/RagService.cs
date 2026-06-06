using Azure;
using Azure.Search.Documents;
using Azure.Search.Documents.Indexes;
using Azure.Search.Documents.Indexes.Models;
using Azure.Search.Documents.Models;
using Day26_RagWithPdf.Models;
using Microsoft.Extensions.AI; 
using System.Text;
using UglyToad.PdfPig;

namespace Day26_RagWithPdf
{
    public class RagService
    {
        private readonly IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator;
        private readonly IChatClient chatClient;
        private readonly string endpoint;
        private readonly string apiKey;

        public RagService(IConfiguration configuration,
                IEmbeddingGenerator<string, Embedding<float>> embeddingGenerator, IChatClient chatClient)
        {
            this.embeddingGenerator = embeddingGenerator;
            this.chatClient = chatClient;
            endpoint = configuration["AzureSearch:Endpoint"]!;
            apiKey = configuration["AzureSearch:ApiKey"]!;
        }

        internal async Task<List<string>> GetExistingIndexes()
        {
            var indexClient = new SearchIndexClient(
               new Uri(endpoint),
               new AzureKeyCredential(apiKey));


            var indexes = await indexClient.GetIndexNamesAsync().ToListAsync();
            return indexes;
        }

        private async Task CreateIndexIfItNotExists(string endpoint, string apiKey, string indexName)
        {
            var indexClient = new SearchIndexClient(
                new Uri(endpoint),
                new AzureKeyCredential(apiKey));


            var indexes = await indexClient.GetIndexNamesAsync().ToListAsync();

            if (indexes.Contains(indexName, StringComparer.OrdinalIgnoreCase))
            {
                return;
            }

            var fields = new FieldBuilder().Build(typeof(DocumentFragment));

            var vectorSearch = new VectorSearch
            {
                Profiles =
            {
                new VectorSearchProfile("vector-profile", "hnsw-algorithm")
            },
                Algorithms =
            {
                new HnswAlgorithmConfiguration("hnsw-algorithm")
            }
            };

            var searchIndex = new SearchIndex(indexName)
            {
                Fields = fields,
                VectorSearch = vectorSearch
            };

            await indexClient.CreateIndexAsync(searchIndex);
        }

        internal async Task ProcessPDF(IFormFile file)
        {
            var indexName = Path.GetFileNameWithoutExtension(file.FileName).Replace(" ", "-").ToLower();
            await CreateIndexIfItNotExists(endpoint, apiKey, indexName);

            var searchClient = new SearchClient(
                                        new Uri(endpoint),
                                        indexName,
                                        new AzureKeyCredential(apiKey));

            var documents = new List<DocumentFragment>();

            using var stream = file.OpenReadStream();
            var fragments = GetPages(stream);

            for (int i = 0; i < fragments.Count; i++)
            {
                var embedding = await embeddingGenerator.GenerateVectorAsync(fragments[i]);
                var validName = Path.GetFileNameWithoutExtension(file.FileName).Replace(" ", "-");
                documents.Add(new()
                {
                    Id = $"{validName}-{i}-{Guid.NewGuid()}",
                    Content = fragments[i],
                    FragmentNumber = i,
                    Embedding = embedding.ToArray()
                });

            }

            if (documents.Count > 0)
            {
                await searchClient.UploadDocumentsAsync(documents);
            }
        }

        private List<string> GetPages(Stream pdfStream)
        {
            using var document = PdfDocument.Open(pdfStream);

            return document.GetPages().Select(x => x.Text).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        }

        internal async Task<string> AnswerQuestion(string indexName, string question)
        {
            var searchClient = new SearchClient(
                      new Uri(endpoint),
                    indexName,
                    new AzureKeyCredential(apiKey));

            var questionEmbedding = await embeddingGenerator.GenerateVectorAsync(question);

            var top = 2;

            var options = new SearchOptions
                {
                    Size = top,
                    Select = { nameof(DocumentFragment.Id),
                    nameof(DocumentFragment.Content),
                     nameof(DocumentFragment.FragmentNumber)
                }
            };

            options.VectorSearch = new()
            {
                Queries =
                {
                    new VectorizedQuery(questionEmbedding)
                    {
                        KNearestNeighborsCount = top,
                        Fields = { nameof(DocumentFragment.Embedding) }
                    }
                }
            };

            var response = await searchClient.SearchAsync<DocumentFragment>(null, options);

            var foundFragments = new List<DocumentFragment>();

            var minimumScore = 0.6f;
            await foreach (var item in response.Value.GetResultsAsync())
            {
                if (item.Score < minimumScore)
                    continue;

                foundFragments.Add(item.Document);
            }

            if (!foundFragments.Any())
            {
                return "The provided documentation does not answer the question asked.";
            }

            var fragmentNumbers = foundFragments
                                   .SelectMany(f => new[]
                                   {
                                        f.FragmentNumber - 1, // 9
                                        f.FragmentNumber, // 10
                                        f.FragmentNumber + 1 // 11
                                   })
                                   .Where(n => n >= 0)
                                   .Distinct()
                                   .OrderBy(n => n)
                                   .ToList();

            // FragmentNumber eq 9 or FragmentNumber eq 10 or FragmentNumber eq 11
            var neighboursFilter = string.Join(
        " or ",
        fragmentNumbers.Select(n => $"{nameof(DocumentFragment.FragmentNumber)} eq {n}"));

            var neighboursOptions = new SearchOptions
            {
                Size = fragmentNumbers.Count,
                Filter = neighboursFilter,
                Select =
        {
            nameof(DocumentFragment.Id),
            nameof(DocumentFragment.Content),
            nameof(DocumentFragment.FragmentNumber)
        }
            };

            var neighbourResponse = await searchClient.SearchAsync<DocumentFragment>("*", neighboursOptions);

            var textFragment = new List<string>();

            await foreach (var item in neighbourResponse.Value.GetResultsAsync())
            {
                textFragment.Add(item.Document.Content);
            }

            textFragment = textFragment
        .Distinct()
        .ToList();

            return await MakeQuestionToAI(question, textFragment);
        }

        private async Task<string> MakeQuestionToAI(string question, List<string> fragmentosDeTexto)
        {
            var systemPromptText = """
        You are an assistant who answers questions using only the provided documentation.

        Rules:
        - Answer using plain text, not Markdown.
        - Do not use external knowledge.
        - If the documentation contains the necessary information, answer even if you have to make a simple inference.
        - You can perform simple arithmetic operations if the numbers are in the documentation.
        - If the question uses a general or informal term, interpret its intent using the available context.
        - If the documentation does not contain enough information to answer, respond simply:
        "The provided documentation does not answer the question asked."

        Answer briefly and directly.
        """;

            /*
                CONTEXT 1

               ----

                CONTEXT 2

               ----

                CONTEXT 3
             */
            var context = $"""
        Available documentation:

        {string.Join("\n\n---\n\n", fragmentosDeTexto)}
        """;


            List<ChatMessage> messages =
            [
                new(ChatRole.System, systemPromptText),
                new(ChatRole.User, context),
                new(ChatRole.User, question)
            ];

            var response = await chatClient.GetResponseAsync(messages);
            return response.Text;
        }
        
    }
}
