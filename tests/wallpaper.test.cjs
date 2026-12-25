const {chromium}=require("playwright");
const {pathToFileURL}=require("url");
const path=require("path");
const fs=require("node:fs");
const assert=require("node:assert/strict");
(async()=>{
 const browser=await chromium.launch({channel:"msedge",headless:true});
 try{
  const page=await browser.newPage({viewport:{width:1250,height:720}});
  const issues=[];
  page.on("pageerror",e=>issues.push(e.message));
  await page.goto(pathToFileURL(path.resolve("wallpaper","index.html")).href);
  const counts=async()=> (await page.locator("#stats b").allTextContents()).map(Number);
  for(let i=0;i<100;i++)await page.mouse.click(40+i*2,210);
  assert.deepEqual(await counts(),[100,100,100,0,0,0]);
  await page.mouse.dblclick(420,190);
  assert.deepEqual(await counts(),[102,102,102,1,0,0]);
  await page.mouse.move(625,317);await page.mouse.down();await page.mouse.move(775,280,{steps:8});await page.mouse.up();
  assert.deepEqual(await counts(),[103,103,102,1,1,0]);
  await page.dispatchEvent("body","mouseup",{button:0});
  assert.deepEqual(await counts(),[103,104,102,1,1,1]);
  const output=path.resolve(process.argv[2]||".build/qa");
  fs.mkdirSync(output,{recursive:true});
  await page.screenshot({path:path.join(output,"web.png")});
  await page.locator("button").click();
  assert.deepEqual(await counts(),[0,0,0,0,0,0]);
  assert.deepEqual(issues,[]);
  console.log("PASS Edge headless: 100 clicks / double click / drag / orphan mouseup / reset");
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
