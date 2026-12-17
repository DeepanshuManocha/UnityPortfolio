// All projects are readable in the HTML even when scripts are disabled.
const search = document.querySelector("#search");
const input = search.querySelector("input");
const count = document.querySelector("#count");
const empty = document.querySelector("#empty");
const normalise = value => value.toLowerCase().replace(/csharp/g, "c#").replace(/[^a-z0-9#]+/g, " ").trim();
const projects = Array.from(document.querySelectorAll("#projects article"), article => ({
  article,
  tokens: normalise([article.id, article.dataset.search, ...Array.from(
    article.querySelectorAll("h3, p, small, a"), element => element.textContent
  )].join(" ")).split(" ")
}));

// Keep short platform names precise (e.g. "Quest" vs "questionnaires").
const platforms = new Set(["quest", "ios", "vr", "mr", "xr", "pc"]);
function filterProjects() {
  const words = normalise(input.value).split(" ");
  let visible = 0;
  for (const {article, tokens} of projects) {
    article.hidden = !words.every(word => platforms.has(word)
      ? tokens.includes(word)
      : tokens.some(token => token.startsWith(word)));
    if (!article.hidden) visible++;
  }
  count.textContent = visible + (visible === 1 ? " project" : " projects");
  empty.hidden = visible > 0;
}

search.hidden = false;
input.addEventListener("input", filterProjects);
window.addEventListener("pageshow", filterProjects);
