proxy_set_header Host $http_host;
proxy_set_header X-Forwarded-For $remote_addr;
proxy_set_header X-FitVM-Channel $channel;
proxy_set_header Forwarded "";
proxy_pass http://app:8080;
