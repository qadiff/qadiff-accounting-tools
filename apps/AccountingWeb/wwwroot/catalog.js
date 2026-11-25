import { byId, element } from "./dom.js";
import { t } from "./text.js";

const pageSize = 8;
// The zero-based page that holds a zero-based list position.
const pageOf = position => (position - position % pageSize) / pageSize;
const normalize = value => value.normalize("NFKC").toLowerCase().trim();

export function createCatalog(onSelect) {
  const list = byId("lesson-list");
  const search = byId("lesson-search");
  const subject = byId("subject");
  const filters = [...document.querySelectorAll("[data-grade]")];
  const previous = byId("previous-lessons");
  const next = byId("next-lessons");
  const controls = [...filters, search, subject, previous, next];
  const byLessonId = new Map();
  const byTopicId = new Map();
  let indexed = [];
  let active;
  let grade = "all";
  let page = 0;
  controls.forEach(control => { control.disabled = true; });

  function matchingLessons() {
    const terms = normalize(search.value).split(/\s+/);
    return indexed.filter(({ lesson, searchText }) =>
      (grade === "all" || grade === String(lesson.grade)) &&
      (!subject.value || subject.value === lesson.category) &&
      terms.every(term => searchText.includes(term)))
      .map(item => item.lesson);
  }

  function updateCurrent() {
    for (const button of list.children) {
      if (button.dataset.lesson === active?.id) button.setAttribute("aria-current", "true");
      else button.removeAttribute("aria-current");
    }
  }

  function select(lesson, { updateUrl = true, reveal = false } = {}) {
    if (reveal) {
      let matches = matchingLessons();
      if (!matches.includes(lesson)) {
        search.value = "";
        subject.value = "";
        grade = String(lesson.grade);
        updateFilters();
        matches = matchingLessons();
      }
      page = pageOf(matches.indexOf(lesson));
      render();
    }

    if (active !== lesson) {
      active = lesson;
      updateCurrent();
      onSelect(lesson);
      if (updateUrl) {
        const url = new URL(location.href);
        url.searchParams.set("lesson", lesson.id);
        history.replaceState(null, "", url);
      }
    }
    if (reveal) {
      byId("lesson-title").focus({ preventScroll: true });
      byId("lesson-title").scrollIntoView();
    }
  }

  function makeTopicButton(lesson) {
    const button = element("button", undefined, "topic-button");
    button.type = "button";
    button.dataset.lesson = lesson.id;
    button.dataset.testid = "lesson-" + lesson.id;
    const arrow = element("span", "›", "topic-arrow");
    arrow.setAttribute("aria-hidden", "true");
    button.append(
      element("span", t("{0}級  ·  {1}", lesson.grade, lesson.category), "topic-meta"),
      element("span", lesson.title, "topic-name"),
      arrow,
    );
    button.addEventListener("click", () => select(lesson));
    return button;
  }

  function render() {
    const matches = matchingLessons();
    const start = page * pageSize;
    const shown = matches.slice(start, start + pageSize);
    list.replaceChildren(...shown.map(makeTopicButton));
    if (matches.length === 0)
      list.append(element("p", t("該当する教材がありません。"), "topic-empty"));
    const counter = matches.length > pageSize
      ? t("{0}–{1} / {2}題", start + 1, start + shown.length, matches.length)
      : t("{0}題", matches.length);
    byId("lesson-count").textContent = counter;
    previous.disabled = start === 0;
    next.disabled = start + pageSize >= matches.length;
    updateCurrent();
  }

  function updateFilters() {
    filters.forEach(button => button.setAttribute("aria-pressed", button.dataset.grade === grade));
    const selected = subject.value;
    const categories = [...new Set(indexed.filter(({ lesson }) => grade === "all" || grade === String(lesson.grade))
      .map(({ lesson }) => lesson.category))].sort((a, b) => a.localeCompare(b, "ja"));
    subject.replaceChildren(new Option(t("すべての科目"), ""), ...categories.map(category => new Option(category)));
    if (categories.includes(selected)) subject.value = selected;
  }

  for (const button of filters) {
    button.addEventListener("click", () => {
      grade = button.dataset.grade;
      page = 0;
      updateFilters();
      const matches = matchingLessons();
      if (matches.length && !matches.includes(active)) select(matches[0]);
      render();
    });
  }
  search.addEventListener("input", () => {
    page = 0;
    render();
  });
  subject.addEventListener("change", () => {
    page = 0;
    render();
  });
  previous.addEventListener("click", () => { page--; render(); });
  next.addEventListener("click", () => { page++; render(); });

  function coverageRow(topic) {
    const row = element("li", undefined, "coverage-row");
    row.id = "topic-" + topic.id;
    const source = element("a", topic.section + " · p." + topic.page, "coverage-source");
    source.href = topic.source.url;
    source.target = "_blank";
    source.rel = "noopener noreferrer";
    source.setAttribute("aria-label", topic.source.label);
    const topicTitle = element("span", topic.title, "coverage-topic");
    const lessonLinks = element("div", undefined, "coverage-lessons");
    for (const lessonId of topic.lessonIds) {
      const lesson = byLessonId.get(lessonId);
      const button = element("button", lesson.title, "coverage-lesson");
      button.type = "button";
      button.addEventListener("click", () => select(lesson, { reveal: true }));
      lessonLinks.append(button);
    }
    row.append(source, topicTitle, lessonLinks);
    return row;
  }

  function renderCoverage(coverage) {
    if (coverage.topics.length === 0) return;
    const groups = new Map();
    for (const topic of coverage.topics) {
      const group = t("{0}級 {1}", topic.grade, topic.category);
      if (!groups.has(group)) groups.set(group, []);
      groups.get(group).push(topic);
    }
    byId("coverage-summary").textContent =
      coverage.topics.some(topic => topic.grade === 1)
        ? t("{0}の対応{1}論点から例題を開けます。1級の題材は各国で使える計算・分析です。", coverage.edition, coverage.topics.length)
        : t("{0}の対応{1}論点から例題を開けます。", coverage.edition, coverage.topics.length);
    byId("coverage-groups").replaceChildren(...[...groups].reverse().map(([group, topics]) => {
      const details = element("details", undefined, "coverage-group");
      const summary = element("summary", t("{0} · {1}論点", group, topics.length));
      const rows = element("ul", undefined, "coverage-rows");
      rows.append(...topics.map(coverageRow));
      details.append(summary, rows);
      return details;
    }));
    byId("coverage").hidden = false;
  }

  return {
    open(lessons, coverage) {
      for (const lesson of lessons) byLessonId.set(lesson.id, lesson);
      for (const topic of coverage.topics) byTopicId.set(topic.id, topic);
      indexed = lessons.map(lesson => ({
        lesson,
        searchText: normalize([
          lesson.title, lesson.description, lesson.category, t("{0}級", lesson.grade),
          ...(lesson.topicIds ?? []).map(id => byTopicId.get(id)?.title ?? ""),
          ...lesson.accounts.map(account => account.name),
        ].join(" ")),
      }));
      const requested = new URL(location.href).searchParams.get("lesson");
      const initial = byLessonId.get(requested) ?? lessons[0];
      page = pageOf(lessons.indexOf(initial));
      controls.forEach(control => { control.disabled = false; });
      updateFilters();
      renderCoverage(coverage);
      render();
      select(initial, { updateUrl: false });
    },
    showLessonTopics(lesson) {
      const area = byId("lesson-topics");
      area.hidden = !lesson.topicIds?.length;
      if (area.hidden) return;
      const topics = lesson.topicIds.map(id => byTopicId.get(id));
      const list = element("ul");
      for (const topic of topics) {
        const link = element("a", topic.title);
        link.href = "#" + "topic-" + topic.id;
        link.addEventListener("click", () => {
          byId("topic-" + topic.id).closest("details").open = true;
        });
        const item = element("li");
        item.append(link);
        list.append(item);
      }
      area.replaceChildren(element("h3", t("対応する論点")), list);
    },
  };
}
