const {chromium} = require('playwright'), assert = require('node:assert/strict');
(async()=>{
 const browser=await chromium.launch({executablePath:process.env.CHROMIUM_PATH || undefined});
 try {
 const page=await browser.newPage({offline:true, reducedMotion:"reduce"});
 const errors=[];
 page.on("pageerror",e=>errors.push(String(e)));
 page.on("request",r=>{if(r.url().startsWith("http")) errors.push(r.url())});
 await page.setContent(require("fs").readFileSync(process.argv[2],"utf8"));
 for(const [width,height] of [[1200,760],[900,650],[768,820],[390,844],[320,720]]) {
   await page.setViewportSize({width,height});
   for(let i=0;i<5;i++) {
     await page.locator('nav button').nth(i).click();
     assert.equal(await page.locator("figure img:visible").count(),1);
     assert.equal(await page.locator("nav [aria-pressed=true]").count(),1);
     assert(await page.evaluate(()=>document.documentElement.scrollWidth<=innerWidth && [...document.images].every(i=>i.naturalWidth>0)));
   }
   await page.keyboard.press("ArrowRight");
   assert.equal(await page.innerText('#counter'),'01 / 05');
   await page.click('#prev');
   assert.equal(await page.innerText('#counter'),'05 / 05');
 }
 assert.deepEqual(errors,[]);
 console.log('25 screenshot layouts, navigation, wrapping, offline checks passed');
 }finally{await browser.close()}
})()
