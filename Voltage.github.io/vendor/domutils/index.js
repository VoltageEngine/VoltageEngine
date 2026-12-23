'use strict';

// domutils 4 dropped these guards; css-select 4/5 and cheerio still call them on domutils.
const { isTag, isCDATA, isText, isComment, isDocument, hasChildren } = require('domhandler');

module.exports = { ...require('domutils-upstream'), isTag, isCDATA, isText, isComment, isDocument, hasChildren };
