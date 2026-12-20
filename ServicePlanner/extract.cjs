// Read literals from the pinned source tree without evaluating remote TypeScript.
const fs = require('node:fs'), path = require('node:path');
const ts = require('typescript'), dir = process.argv[2];
function variable(file, name) {
  const text = fs.readFileSync(path.join(dir,file+'.ts'),'utf8');
  const tree = ts.createSourceFile(file+'.ts',text,ts.ScriptTarget.Latest,true);
  if (tree.parseDiagnostics.length) throw Error(file+' has invalid syntax');
  for (const stmt of tree.statements) for (const d of stmt.declarationList?.declarations || []) {
    if (d.name.text !== name) continue;
    let n = d.initializer;
    while (ts.isAsExpression(n) || ts.isSatisfiesExpression(n)) n = n.expression;
    return n;
  }
  throw Error('Missing '+name);
}
const dark = {name:'黑暗物质',price:1,positiveTag:-4};
function value(n) {
  if (ts.isStringLiteral(n)) return n.text;
  if (ts.isNumericLiteral(n)) return Number(n.text);
  if (ts.isPrefixUnaryExpression(n) && n.operator===ts.SyntaxKind.MinusToken) return -value(n.operand);
  if (ts.isArrayLiteralExpression(n)) return n.elements.map(value);
  if (ts.isObjectLiteralExpression(n)) return Object.fromEntries(n.properties.map(p=>[key(p.name),value(p.initializer)]));
  if (ts.isPropertyAccessExpression(n) && n.expression.getText()==='DARK_MATTER_META_MAP' && Object.hasOwn(dark,n.name.text)) return dark[n.name.text];
  throw Error('Unsupported literal: '+n.getText());
}
function key(n){return ts.isComputedPropertyName(n)?String(value(n.expression)):n.text;}
const out={};
for(const [file,decl,fields] of [
  ['foods','FOOD_LIST','id name price positiveTags negativeTags recipes'],
  ['ingredients','INGREDIENT_LIST','id name tags'],
  ['drinks','BEVERAGE_LIST','id name tags price'],
  ['guests','SPECIAL_GUEST_LIST','id name positiveTags negativeTags beverageTags'],
  ['normal','NORMAL_GUEST_LIST','id name maps positiveTags beverageTags'],
]){
  out[file]=variable(file,decl).elements.map(row=>Object.fromEntries(row.properties
    .filter(p=>fields.split(' ').includes(p.name.text)).map(p=>[p.name.text,value(p.initializer)])));
  if(!out[file].length || out[file].some(r=>!Number.isInteger(r.id)||!r.name) ||
    new Set(out[file].map(r=>r.id)).size!==out[file].length) throw Error('Invalid '+file);
}
for(const [key,decl] of [['foodTags','FOOD_TAG_MAP'],['drinkTags','BEVERAGE_TAG_MAP']])
  out[key]=value(variable('tags',decl));
process.stdout.write(JSON.stringify(out));
