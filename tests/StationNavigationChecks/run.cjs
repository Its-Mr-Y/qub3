'use strict';
// Compile the station's actual navigation and IMGUI controls with synthetic layout/repaint events.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const { execFileSync } = require('node:child_process');
const source = file => fs.readFileSync(path.join(__dirname, '../../native/Unity/Assets/QUB3/Runtime', file), 'utf8');
const ui = source('StationUI.cs');
const styles = source('StationUIStyles.cs');
const workshop = source('StationUIWorkshop.cs');
const market = source('StationUIMarket.cs');
const storage = source('StationUIStorage.cs');
function between(text, first, last) {
  const start = text.indexOf(first);
  const end = text.indexOf(last, start + first.length);
  assert(start >= 0 && end > start, first);
  return text.slice(start, end);
}
const host = [
  'using System; using System.Linq; using System.Collections.Generic; using System.Globalization;',
  'using Qub3.Native; using Newtonsoft.Json.Linq; using Mathf = System.Math; partial class Probe {',
  between(ui, 'void SetTab(int value)', '#if DEVELOPMENT_BUILD'),
  between(ui, 'void NavigateStation(', 'bool Send('),
  between(ui, 'bool Act(', 'public bool RefreshBook('),
  between(ui, 'static long Number(', '// Cockpit 04'),
  between(ui, 'long Vault(', 'void ChangeLo('),
  between(market, 'sealed class MarketBoard', '\n    }'),
  between(storage, 'FishBuyerPresentation legacyFishReview;', '\n    }'),
  between(styles, 'bool Click(', '// Navigation remains'),
  between(ui, 'void OnGUI()', 'void DrawStation()'),
  'void WorkshopStrip() { bool narrow = contentWidth < 640;',
  between(ui, 'bool splitTabs =', 'var line = GUILayoutUtility.GetRect('),
  '}',
  between(ui, 'void WorkshopTab(', 'void StatSeparator()'),
  between(ui, 'void ExchangeViewButton(', 'void Exchange()'),
  between(workshop, 'void BrowseRecipes(', 'void CraftPane('),
  between(styles, 'bool StationActionReady', '// Server action button'),
  between(styles, 'void Select(string id', '\n    }'),
  // Replace just the screen contents with a test-provided list of controls and a viewport.
  between(ui, 'void DrawScreen(float uiScale)', 'float sw ='),
  'draw(); GUILayoutUtility.rect = viewportRect;',
  between(ui, 'GUILayout.EndScrollView();', '// Browser .stationhead /'),
  '}',
].join('\n');
const out = fs.mkdtempSync(path.join(os.tmpdir(), 'qub3-station-navigation-'));
try {
  const dotnet = process.env.DOTNET || 'dotnet';
  const file = path.join(out, 'Host.cs');
  fs.writeFileSync(file, host);
  execFileSync(
    dotnet,
    [
      'build',
      path.join(__dirname, 'StationNavigationChecks.csproj'),
      '--nologo',
      '-v:q',
      '-p:ExtractedHost=' + file,
      '-p:BaseIntermediateOutputPath=' + path.join(out, 'obj') + path.sep,
      '-o',
      out,
    ],
    { stdio: 'inherit' },
  );
  execFileSync(dotnet, [path.join(out, 'StationNavigationChecks.dll')], { stdio: 'inherit' });
} finally {
  fs.rmSync(out, { recursive: true, force: true });
}
