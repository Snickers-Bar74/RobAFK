"use strict";
const get = selector => document.querySelector(selector);
const menu = get("#menu");
function openNav(open) {
  menu.setAttribute("aria-expanded", open);
  get("#links").classList.toggle("open", open);
}
menu.onclick = () => openNav(menu.getAttribute("aria-expanded") === "false");
document.addEventListener("click", event => {
  if (!menu.contains(event.target)) openNav(false);
});
document.addEventListener("keydown", event => {
  if (event.key === "Escape" && get("#links").classList.contains("open")) {
    openNav(false);
    menu.focus();
  }
});
function showWinter() {
  get("#winter").open = true;
}
get(".version").onclick = showWinter;
if (location.hash === "#winter") showWinter();

// The browser animates two repeating textures, independently of the demo clock.
const flakes = get(".flakes");
function snowLayer(count, scale) {
  let dots = "";
  const n = () => Math.floor(Math.random() * 494) + 3;
  for (let i = 0; i < count; i++) {
    const r = (.5 + Math.random() * scale).toFixed(1);
    const alpha = (.2 + Math.random() * .62).toFixed(2);
    dots += '<circle cx="'+n()+'" cy="'+n()+'" r="'+r+'" opacity="'+alpha+'"/>';
  }
  const svg = '<svg xmlns="http://www.w3.org/2000/svg" width="500" height="500" fill="white">'+dots+'</svg>';
  return "url(data:image/svg+xml;base64," + btoa(svg) + ")";
}
flakes.style.setProperty("--far", snowLayer(108, .85));
flakes.style.setProperty("--near", snowLayer(24, 1.65));
const weather = get("#weather");
weather.onclick = () => {
  flakes.hidden = !flakes.hidden;
  weather.setAttribute("aria-pressed", !flakes.hidden);
};

const previews = {
  farming: {
    title: get(".copy h2").textContent,
    body: get(".copy > p").textContent,
    views: [
      ["Once","autopilot","Start with the built-in six-table route. A single run stops after the last harvest."],
      ["Repeat","repeat","Choose how often to check the tables. Press F8 to stop the loop."],
      ["Overnight","overnight","Set a local cutoff time and a harvest interval. Keep the game focused."],
      ["Macros","home","Record the walk, harvest and return for your own room layout."]
    ]
  },
  prices: {
    title: "See the price before you pick it up.",
    body: "Open your Bag, a box, a safe or a trunk to see estimated values above recognized stacks. The catalog has 512 priced variants, with separate values for each rarity.",
    views: [
      ["Inventory","stack-prices","Keep the English Bag heading visible. A tooltip or partly hidden stack can prevent a match."],
      ["Labels","loot-editor","Show the stack total or compare items by value per occupied slot."],
      ["Highlights","loot-highlights","Choose a minimum value for gold outlines. Exotic items can pulse to catch your eye."],
      ["Rarity colors","loot-colors","Adjust the label colors for Common, Uncommon, Epic, Legendary and Exotic items."]
    ]
  },
  collections: {
    title: "Know what to keep.",
    body: "A cyan bookmark means an item can go toward a collection. Check which of the 34 collections use it and how many copies each one takes.",
    views: [
      ["Collection list","collections","Filter the catalog by collection. The bookmark shows eligibility, even if you already turned the item in."],
      ["Item details","collection-detail","Alcohol belongs to two collections. Each one requires ten bottles."],
      ["In the Bag","loot-highlights","Pick one collection to highlight or show all 108 eligible item variants."]
    ]
  },
  worth: {
    title: "See what each trip adds.",
    body: "Track the combined value of your Bag and one Large Nightstand. Enable auto-scan and open the same nightstand each time, or enter both totals by hand.",
    views: [
      ["Overview","net-worth","See the estimated solo sale total with a 50% bonus. The chart keeps your original Bag and Large Nightstand values."],
      ["History","net-worth-history","Review up to 250 changes stored on your PC. These example totals were entered manually."]
    ]
  },
  visuals: {
    title: "Tune the view.",
    body: "Compare color presets on a game scene or build your own crosshair. The popup can keep its winter scene with falling snow, stay still or switch back to Classic.",
    views: [
      ["Colors","colours","The color filter affects all monitors while ROB RUN has focus. Switching away restores the previous colors."],
      ["Crosshairs","crosshairs","Try 24 presets and preview the selected crosshair at the center of your screen."],
      ["Editor","crosshair-editor","Set shape, size, color, gap and opacity. Save up to 32 custom designs."],
      ["Classic","classic","Choose Classic in Settings and save to switch back to the original dark popup."]
    ]
  }
};
const tabs = [...document.querySelectorAll('[role="tab"]')];
function selectTab(active) {
  const item = previews[active.id];
  for (const tab of tabs) {
    tab.setAttribute("aria-selected", tab === active);
    tab.tabIndex = tab === active ? 0 : -1;
  }
  get("#feature").setAttribute("aria-labelledby", active.id);
  get(".copy h2").textContent = item.title;
  get(".copy > p").textContent = item.body;
  const views = get("#views");
  views.replaceChildren();
  for (const [name, file, caption] of item.views) {
    const option = document.createElement("button");
    option.textContent = name;
    option.onclick = () => {
      for (const button of views.children) button.setAttribute("aria-pressed", button === option);
      get("#screen").src = "media/" + file + ".png";
      get("#screen").classList.toggle("wide", file === "stack-prices");
      get("#screen").alt = active.textContent + " in RobAFK, " + name;
      get(".caption").textContent = caption;
    };
    views.append(option);
  }
  views.firstChild.click();
}
tabs.forEach((tab, i) => {
  tab.onclick = () => {
    selectTab(tab);
    if (get("#features").getBoundingClientRect().top > 80) {
      get("#features").scrollIntoView();
    }
  };
  tab.onkeydown = event => {
    const last = tabs.length - 1;
    const next = {ArrowRight:(i+1)%tabs.length, ArrowLeft:(i+last)%tabs.length, Home:0, End:last}[event.key];
    if (next === undefined) return;
    event.preventDefault();
    tabs[next].focus();
    selectTab(tabs[next]);
  };
});
selectTab(tabs[0]);

const dialog = get("dialog");
const route = get("#route");
const tables = get("#tables");
const stages = ["Ready to start", "Harvesting table 1", "Harvesting table 2", "Harvesting table 3",
  "Harvesting table 4", "Harvesting table 5", "Harvesting table 6", "Depositing into the nightstand",
  "Walking back to the corner", "Harvest complete"];
const last = stages.length - 1;
let step = 0, timer = null;
for (let i = 1; i <= 6; i++) {
  const table = document.createElement("span");
  table.innerHTML = '<svg aria-hidden="true"><use href="#sprout"/></svg>' + i;
  tables.append(table);
}
function renderDemo() {
  const paused = !timer && step > 0 && step < last;
  get("#start span").textContent = timer ? "Pause" : paused ? "Resume" : step === last ? "Replay" : "Start";
  get("#toggle span").textContent = route.hidden ? "Show" : "Hide";
  get("#status").textContent = (paused ? "Paused · " : "") + stages[step];
  get(".progress i").style.width = step / last * 100 + "%";
  [...tables.children].forEach((table,i) => {
    table.className = step > i+1 ? "done" : step === i+1 ? "current" : "";
  });
}
function pause() {
  clearInterval(timer);
  timer = null;
}
function stopDemo() {
  pause();
  step = 0;
  route.hidden = false;
  renderDemo();
}
get("#start").onclick = () => {
  if (timer) pause();
  else {
    if (!step || step === last) step = 1;
    timer = setInterval(() => {
      if (++step === last) pause();
      renderDemo();
    }, 1150);
  }
  renderDemo();
};
get("#stop").onclick = stopDemo;
get("#toggle").onclick = () => {
  route.hidden = !route.hidden;
  renderDemo();
};
document.querySelectorAll(".demo").forEach(button => {
  button.onclick = () => {
    stopDemo();
    dialog.showModal();
    get("#start").focus();
  };
});
dialog.onclose = stopDemo;
dialog.onkeydown = event => {
  const action = {F5:"#start",F8:"#stop",F9:"#toggle"}[event.key];
  if (!action || event.ctrlKey || event.altKey || event.metaKey) return;
  event.preventDefault();
  if (!event.repeat) get(action).click();
};
