using Day26_RagWithPdf.Models;
using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;

namespace Day26_RagWithPdf.Controllers
{
    public class HomeController(RagService service) : Controller
    {
        public async Task<IActionResult> Index()
        {
            await LoadIndexes();
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> UploadPdf(IFormFile file)
        {
            await service.ProcessPDF(file);
            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> Ask(string indexName, string question)
        {
            string response = await service.AnswerQuestion(indexName, question);
            await LoadIndexes();
            ViewBag.IndexName = indexName;
            ViewBag.Response = response;
            ViewBag.Question = question;
            return View("Index");
        }

        private async Task LoadIndexes()
        {
            List<string> indices = await service.GetExistingIndexes();
            ViewBag.Indexes = indices;
        }
    }
}
