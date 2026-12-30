# WakeDog website

The source of <https://icodepoet.github.io/wakedog/>. Every page is a Markdown file in this folder. A change on main is published by [`pages.yml`](../.github/workflows/pages.yml).

- The pictures come from [`assets/mascot/`](../assets/mascot) and [`docs/images/`](../docs/images). The workflow copies them to `site/images/`, which is not in the repository.
- When a platform is added or its status changes, update `index.md` and `compare.md`, and give the platform its own page.
- The words in [wakedog-models](https://github.com/iCodePoet/wakedog-models) change often, so link to the collection and don't repeat its list or grades here.
- Every page needs a `title` and a `description` in its front matter. Search engines show them, so write what someone would search for, and only claim what is true today.

To see the site on your computer, with Ruby installed:

```sh
gem install jekyll jekyll-seo-tag jekyll-sitemap webrick
scripts/copy-site-images.sh
jekyll serve --source site --destination /tmp/wakedog-site
```
