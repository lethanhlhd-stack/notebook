const http = require('node:http');
const fs = require('node:fs');
const path = require('node:path');
http.createServer((req,res)=>{
  if (req.url !== '/') { res.writeHead(404).end(); return; }
  res.setHeader('content-type','text/html; charset=utf-8');
  fs.createReadStream(path.join(__dirname,'lich-thang','dist','index.html')).pipe(res);
}).listen(4175,'127.0.0.1',()=>console.log('Local URL http://127.0.0.1:4175/'));
