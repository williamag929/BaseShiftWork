#!/bin/bash
# Creates or updates everything in AWS. Run it in CloudShell:
#   bash server/aws.sh <email for the alarms> <documents bucket> <photos bucket>
# Later, to apply a change of server/aws.yml: bash server/aws.sh
# If the server was lost: bash server/aws.sh --new-server
set -euo pipefail
cd "$(dirname "$0")"
stack=loqzen
options=()
ubuntu() { aws ssm get-parameter --name /aws/service/canonical/ubuntu/server/24.04/stable/current/amd64/hvm/ebs-gp3/ami-id --query Parameter.Value --output text; }

# Only "does not exist" means a new one. With any other error it stops, and nothing changes.
if ! state=$(aws cloudformation describe-stacks --stack-name $stack --query 'Stacks[0].StackStatus' --output text 2>&1); then
  [[ "$state" == *"does not exist"* ]] || { echo "$state"; exit 1; }
  state=""
fi
if [ "$state" = ROLLBACK_COMPLETE ] || [ "$state" = ROLLBACK_FAILED ]; then
  # What is left of a first try that failed. It holds nothing.
  aws cloudformation delete-stack --stack-name $stack
  aws cloudformation wait stack-delete-complete --stack-name $stack
  state=""
fi

if [ -z "$state" ]; then
  [ $# -eq 3 ] || { echo "Usage: bash server/aws.sh <email> <documents bucket> <photos bucket>"; exit 1; }
  for bucket in "$2" "$3"; do aws s3api head-bucket --bucket "$bucket" >/dev/null || { echo "The bucket $bucket does not exist in this account."; exit 1; }; done

  vpc=$(aws ec2 describe-vpcs --filters Name=is-default,Values=true --query 'Vpcs[0].VpcId' --output text)
  subnet=$(aws ec2 describe-subnets --filters "Name=vpc-id,Values=$vpc" Name=map-public-ip-on-launch,Values=true --query 'Subnets[0].SubnetId' --output text)
  # Only here and with --new-server: with another image AWS replaces the server.
  image=$(ubuntu)
  provider=$(aws iam list-open-id-connect-providers --query "OpenIDConnectProviderList[?ends_with(Arn, 'token.actions.githubusercontent.com')].Arn | [0]" --output text)
  [ "$provider" = None ] && provider=""
  options=(--parameter-overrides "Email=$1" "DocumentsBucket=$2" "PhotosBucket=$3" "VpcId=$vpc" "SubnetId=$subnet" "ImageId=$image" "GithubProviderArn=$provider" "Branch=${BRANCH:-main}")
elif [ "${1:-}" = --new-server ]; then
  read -rp "This makes an empty server and gives it the address of the one there is now. Write yes to go on: " answer
  [ "$answer" = yes ] || exit 1
  # Another size of disk always makes AWS create another server, even if the image is the same.
  disk=$(aws cloudformation describe-stacks --stack-name $stack --query "Stacks[0].Parameters[?ParameterKey=='DiskGb'].ParameterValue | [0]" --output text)
  options=(--parameter-overrides "ImageId=$(ubuntu)" "DiskGb=$((disk + 1))")
fi

aws cloudformation deploy --stack-name $stack --template-file aws.yml --capabilities CAPABILITY_IAM --no-fail-on-empty-changeset "${options[@]}"

# Here and not in aws.yml, because there it would not let AWS undo a first try that failed.
server=$(aws cloudformation describe-stacks --stack-name $stack --query "Stacks[0].Outputs[?OutputKey=='Server'].OutputValue | [0]" --output text)
aws ec2 modify-instance-attribute --instance-id "$server" --disable-api-termination
aws ec2 modify-instance-attribute --instance-id "$server" --block-device-mappings 'DeviceName=/dev/sda1,Ebs={DeleteOnTermination=false}'

# The first time, the keys that nobody has to choose. The others are filled in the console.
versions=$(aws secretsmanager describe-secret --secret-id loqzen/production --query 'length(keys(VersionIdsToStages || `{}`))' --output text)
if [ "$versions" = 0 ]; then
  new() { openssl rand -hex "$1"; }
  file=$(mktemp)
  trap 'rm -f "$file"' EXIT
  cat > "$file" <<END
{
  "POSTGRES_PASSWORD": "$(new 24)",
  "JWT_SECRET_KEY": "$(new 48)",
  "SECRETS_KEY": "$(new 48)",
  "METRICS_SCRAPE_TOKEN": "$(new 32)",
  "GRAFANA_ADMIN_PASSWORD": "$(new 16)",
  "FIREBASE_API_KEY": "",
  "SMTP_PASSWORD": "",
  "OPENWEATHER_API_KEY": "",
  "API_AUTH_TOKEN": "",
  "STRIPE_SECRET_KEY": "",
  "STRIPE_WEBHOOK_SECRET": ""
}
END
  aws secretsmanager put-secret-value --secret-id loqzen/production --secret-string "file://$file" >/dev/null
  echo "The secret loqzen/production has new keys. Fill the empty ones in the console."
fi

aws cloudformation describe-stacks --stack-name $stack --query 'Stacks[0].Outputs[].[OutputKey,OutputValue]' --output table
