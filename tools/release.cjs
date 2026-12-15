#!/usr/bin/env node
'use strict';
// The operator command and delivery workflow share one packager.
require('./deploy/package.cjs')
  .main()
  .catch(error => {
    console.error('release: ' + error.message);
    process.exitCode = 1;
  });
