# domutils compatibility wrapper

The domutils advisories are fixed only in domutils 4.1.0, but the newest cheerio, cheerio-select and css-select 4/5 releases still expect the domutils 2/3 API. Version 4 no longer exports the `isTag`, `isCDATA`, `isText`, `isComment`, `isDocument` and `hasChildren` guards, so forcing it on those packages fails with `adapter.isTag is not a function`.

This private workspace re-exports the unmodified registry release (installed as `domutils-upstream`) and adds the guards back from domhandler. It contains no copied upstream code, so `npm audit` still checks the real domutils version.

Remove it, its workspace and development dependency entries, and the `domutils` override once Docusaurus depends on packages that request domutils 4 themselves.
