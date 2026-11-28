// Таблиця рядків для HANDOFF.md (між маркерами STRINGS:BEGIN/END)
const fs = require('fs'), path = require('path');
const src = fs.readFileSync(path.join(__dirname, '..', 'strings.js'), 'utf8');
const window = {}; eval(src);
const cell = s => (s || '').replace(/\|/g, '\\|').replace(/\n/g, ' ');
let md = '| Ключ | uk | en | Примітка |\n|---|---|---|---|\n';
for (const [k, v] of Object.entries(window.STR)) md += `| \`${k}\` | ${cell(v.uk)} | ${cell(v.en)} | ${cell(v.note)} |\n`;
const hp = path.join(__dirname, '..', 'HANDOFF.md'); let h = fs.readFileSync(hp, 'utf8');
h = h.replace(/(<!-- STRINGS:BEGIN -->\n)[\s\S]*?(<!-- STRINGS:END -->)/, `$1${md}$2`);
fs.writeFileSync(hp, h); console.log(Object.keys(window.STR).length, 'рядків');
