using Day26_RagWithPdf;
using Microsoft.Extensions.AI;
using OpenAI.Embeddings;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();

builder.Services.AddTransient<RagService>();

builder.Services.AddSingleton<IChatClient>(sp =>
{
    var configuration = sp.GetRequiredService<IConfiguration>();
    var llaveOpenAI = configuration["OPENAI_KEY"]!;
    var cliente = new OpenAI.Chat.ChatClient("gpt-5.4-mini", llaveOpenAI).AsIChatClient();
    return cliente;
});

builder.Services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(sp =>
{
    var configuration = sp.GetRequiredService<IConfiguration>();
    var apiKey = configuration["OPENAI_KEY"]!;
    var modeloEmbeddings = configuration["EMBEDDING_GENERATOR_MODEL"];

    var cliente = new EmbeddingClient(modeloEmbeddings, apiKey);
    return cliente.AsIEmbeddingGenerator();
});


var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();
