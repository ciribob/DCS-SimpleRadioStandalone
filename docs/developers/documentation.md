---
title: This documentation
parent: For developers
nav_order: 5
---

# This documentation

The documentation is in the `docs` folder of the repository, next to the code, so that a single pull request can change both. GitHub Pages turns it into this website, which replaces the old wiki.

- Each page is a Markdown file. The lines between `---` at the top set its title and its position in the menu.
- To make a small change, press **Improve this page** at the bottom of a page.
- Link to other pages by file name, such as `[Presets](client/presets.md)`. These links work on the website and on GitHub.
- If something differs from the last release, put `{: .new }` on the line above the paragraph. Remove it a release or two later.
- `docs/architecture` is for people who work on the code. It isn't published on the website.

You don't need to install anything to change the website. To preview it locally, install Ruby and run `bundle exec jekyll serve` in `docs`, with the gems `github-pages` and `jekyll-remote-theme`.
