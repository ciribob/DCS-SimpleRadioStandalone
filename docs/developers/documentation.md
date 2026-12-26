---
title: This documentation
parent: For developers
nav_order: 5
---

# This documentation

It is in the folder `docs` of the repository, next to the code, so that a change to SRS and its documentation are one pull request. GitHub Pages makes the website from it. It replaces the old wiki.

- Each page is a Markdown file. The lines between `---` at the top give it a title and a place in the menu.
- For a small change, press **Improve this page** at the bottom of a page.
- Link to other pages by their file, such as `[Presets](client/presets.md)`. That works on the website and on GitHub.
- If something is different from the last release, put `{: .new }` on the line above the paragraph. Remove it a release or two later.
- `docs/architecture` is for people who work on the code, and isn't part of the website.

The website needs no programs to build. To see it before you publish, install Ruby and run `bundle exec jekyll serve` in `docs`, with the gems `github-pages` and `jekyll-remote-theme`.
